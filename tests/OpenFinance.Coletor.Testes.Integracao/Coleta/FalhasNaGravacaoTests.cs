using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A gravação do desfecho com a política e a cerca do lease no MongoDB (T006, US1, US2).</summary>
public sealed class FalhasNaGravacaoTests(ContainersFixture containers) : IDisposable
{
    private const string Estavel = Fixtures.BancoEstavel;

    private readonly IMongoDatabase _banco = new MongoClient(containers.ConexaoDoMongo).GetDatabase($"falhas-{Guid.NewGuid():N}");

    public void Dispose() => _banco.Client.DropDatabase(_banco.DatabaseNamespace.DatabaseName);

    private RepositorioDeFluxosMongo Repositorio() => new(_banco);

    private IMongoCollection<BsonDocument> Colecao => _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);

    private async Task<FluxoPego> PegarAsync(int falhas = 0, string estado = EstadosDoFluxo.Ativo)
    {
        await Indices.CriarAsync(_banco, CancellationToken.None);
        await Repositorio().GarantirAsync(
            [new FluxoDesejado
            {
                Transmissora = Estavel,
                ConsentId = "c-1",
                Familia = Familias.Contas,
                ResourceId = "r-1",
                Fluxo = "transacoes",
                Estado = EstadosDoFluxo.Ativo,
                ConsentimentoAutorizado = true,
                RecursoDisponivel = true,
                Periodicidade = "P1D",
            }],
            DateTimeOffset.UtcNow.AddSeconds(-1),
            CancellationToken.None);
        await Colecao.UpdateOneAsync(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Set("falhasSeguidas", falhas));
        var agora = DateTimeOffset.UtcNow;
        var pego = Assert.Single(await Repositorio().PegarAsync(Estavel, 1, "a", agora, agora.AddMinutes(2), CancellationToken.None));
        if (estado != EstadosDoFluxo.Ativo)
        {
            await Colecao.UpdateOneAsync(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Set("estado", estado));
        }

        return pego;
    }

    private async Task<BsonDocument> FluxoAsync() => await Colecao.Find(FilterDefinition<BsonDocument>.Empty).FirstAsync();

    private static ResultadoDaExecucao Com(string desfecho, FluxoPego pego, DateTimeOffset agora, string? codigo = null) =>
        new(desfecho, CodigoDeErro: codigo, Reacao: PoliticaDeDesfecho.Aplicar(desfecho, pego.FalhasSeguidas, agora, null, 0));

    [Fact]
    public async Task A_falha_soma_e_o_sucesso_zera()
    {
        var pego = await PegarAsync(falhas: 2);
        var agora = DateTimeOffset.UtcNow;
        Assert.Equal(2, pego.FalhasSeguidas);

        Assert.True(await Repositorio().GravarResultadoAsync(pego, Com(DesfechoDaColeta.FalhaTransitoria, pego, agora, "500"), agora, CancellationToken.None));
        var depois = await FluxoAsync();
        Assert.Equal(3, depois["falhasSeguidas"].AsInt32);
        Assert.Equal("500", depois["ultimoCodigoDeErro"].AsString);
        Assert.Equal(agora.AddHours(2).UtcDateTime, depois["proximoVencimento"].ToUniversalTime(), TimeSpan.FromMilliseconds(1));

        await Colecao.UpdateOneAsync(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Set("proximoVencimento", new BsonDateTime(agora.AddMinutes(-1).UtcDateTime)));
        var outro = Assert.Single(await Repositorio().PegarAsync(Estavel, 1, "a", agora, agora.AddMinutes(2), CancellationToken.None));
        Assert.True(await Repositorio().GravarResultadoAsync(outro, Com(DesfechoDaColeta.Sucesso, outro, agora), agora, CancellationToken.None));
        var zerado = await FluxoAsync();
        Assert.Equal(0, zerado["falhasSeguidas"].AsInt32);
        Assert.True(zerado["ultimoCodigoDeErro"].IsBsonNull);
    }

    [Fact]
    public async Task A_quinta_falha_poe_em_quarentena_e_tira_da_fila()
    {
        var pego = await PegarAsync(falhas: 4);
        var agora = DateTimeOffset.UtcNow;

        Assert.True(await Repositorio().GravarResultadoAsync(pego, Com(DesfechoDaColeta.Timeout, pego, agora), agora, CancellationToken.None));

        var fluxo = await FluxoAsync();
        Assert.Equal((EstadosDoFluxo.EmQuarentena, MotivosDoFluxo.FalhasSeguidas, 5), (fluxo["estado"].AsString, fluxo["motivo"].AsString, fluxo["falhasSeguidas"].AsInt32));
        Assert.Empty(await Repositorio().PegarAsync(Estavel, 1, "a", agora.AddDays(30), agora.AddDays(31), CancellationToken.None));
    }

    [Fact]
    public async Task O_fluxo_desligado_durante_a_coleta_nao_entra_em_quarentena_mas_e_bloqueado()
    {
        var pego = await PegarAsync(falhas: 4, estado: EstadosDoFluxo.Desligado);
        var agora = DateTimeOffset.UtcNow;

        Assert.True(await Repositorio().GravarResultadoAsync(pego, Com(DesfechoDaColeta.FalhaTransitoria, pego, agora), agora, CancellationToken.None));
        var fluxo = await FluxoAsync();
        Assert.Equal((EstadosDoFluxo.Desligado, 5), (fluxo["estado"].AsString, fluxo["falhasSeguidas"].AsInt32));
        Assert.NotEqual(MotivosDoFluxo.FalhasSeguidas, fluxo.GetValue("motivo", BsonNull.Value).ToString());

        await Colecao.UpdateOneAsync(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Set("leaseDono", pego.LeaseDono));
        Assert.True(await Repositorio().GravarResultadoAsync(pego, Com(DesfechoDaColeta.NaoAutorizado, pego, agora), agora, CancellationToken.None));
        var bloqueado = await FluxoAsync();
        Assert.Equal((EstadosDoFluxo.Bloqueado, MotivosDoFluxo.NaoAutorizado), (bloqueado["estado"].AsString, bloqueado["motivo"].AsString));
    }

    [Fact]
    public async Task Quem_perdeu_o_lease_nao_muda_o_estado()
    {
        var pego = await PegarAsync(falhas: 4);
        var agora = DateTimeOffset.UtcNow;
        var perdido = pego with { LeaseNumero = pego.LeaseNumero - 1 };

        Assert.False(await Repositorio().GravarResultadoAsync(perdido, Com(DesfechoDaColeta.RecursoIndisponivel, perdido, agora), agora, CancellationToken.None));

        var fluxo = await FluxoAsync();
        Assert.Equal((EstadosDoFluxo.Ativo, 4), (fluxo["estado"].AsString, fluxo["falhasSeguidas"].AsInt32));
    }

    [Fact]
    public async Task O_laco_aplica_a_politica_e_conta_a_quarentena()
    {
        await PegarAsync(falhas: 4);
        await Colecao.UpdateOneAsync(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Combine(
            Builders<BsonDocument>.Update.Set("leaseAte", BsonNull.Value),
            Builders<BsonDocument>.Update.Set("proximoVencimento", new BsonDateTime(DateTime.UtcNow.AddMinutes(-1)))));
        using var medidas = new Medidas();
        var execucao = new ExecucaoFalsa { Resultado = new ResultadoDaExecucao(DesfechoDaColeta.FalhaTransitoria, CodigoDeErro: "503") };
        var laco = new LacoDaTransmissora(
            Estavel, Repositorio(), execucao, new RegrasDoAgendamento { Espera = TimeSpan.FromMilliseconds(50) }, new IdentidadeDaInstancia("a"),
            new MetricasDaColeta(medidas.Fabrica), TimeProvider.System, NullLogger.Instance, new Random(7));
        using var parar = new CancellationTokenSource();
        var rodando = laco.RodarAsync(parar.Token);

        var limite = DateTime.UtcNow.AddSeconds(30);
        // Espera também a métrica: ela é somada logo depois da gravação, e cancelar no meio a perderia.
        while (((await FluxoAsync())["estado"].AsString != EstadosDoFluxo.EmQuarentena || medidas.Soma("coletor.coleta.quarentenas") < 1) && DateTime.UtcNow < limite)
        {
            await Task.Delay(50);
        }

        await parar.CancelAsync();
        await rodando;
        var fluxo = await FluxoAsync();
        Assert.Equal((EstadosDoFluxo.EmQuarentena, "503"), (fluxo["estado"].AsString, fluxo["ultimoCodigoDeErro"].AsString));
        Assert.Equal(1, medidas.Soma("coletor.coleta.quarentenas"));
        Assert.Single(execucao.Execucoes);
    }

    [Fact]
    public async Task A_transmissora_desligada_fica_fora_do_claim_e_volta_ligada()
    {
        await PegarAsync(falhas: 0);
        await Colecao.UpdateOneAsync(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Combine(
            Builders<BsonDocument>.Update.Set("leaseAte", BsonNull.Value),
            Builders<BsonDocument>.Update.Set("proximoVencimento", new BsonDateTime(DateTime.UtcNow.AddMinutes(-1)))));
        var viva = new OpenFinance.Coletor.Coleta.Configuracao.ConfiguracaoViva(OpenFinance.Coletor.Coleta.Configuracao.ValoresIniciais.Padrao);
        viva.Trocar(OpenFinance.Coletor.Coleta.Configuracao.ValoresIniciais.Padrao, new HashSet<string>([Estavel], StringComparer.OrdinalIgnoreCase));
        var execucao = new ExecucaoFalsa { Resultado = new ResultadoDaExecucao(DesfechoDaColeta.Sucesso) };
        var laco = new LacoDaTransmissora(
            Estavel, Repositorio(), execucao, new RegrasDoAgendamento(), new IdentidadeDaInstancia("a"),
            new MetricasDaColeta(), TimeProvider.System, NullLogger.Instance, new Random(7), viva);

        Assert.Equal(0, await laco.CicloAsync(CancellationToken.None));
        Assert.Empty(execucao.Execucoes);

        viva.Trocar(OpenFinance.Coletor.Coleta.Configuracao.ValoresIniciais.Padrao, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(1, await laco.CicloAsync(CancellationToken.None));
        Assert.Single(execucao.Execucoes);
    }
}
