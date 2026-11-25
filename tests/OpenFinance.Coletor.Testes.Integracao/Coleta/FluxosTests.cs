using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>Os fluxos no MongoDB e a aplicação do resultado da API de Recursos (T037, FR-010, FR-011, FR-013, FR-014).</summary>
public sealed class FluxosTests(ContainersFixture containers)
{
    private const string Mariana = "urn:bancoestavel:MARIANA01";
    private const string Transacoes = $"{Fixtures.BancoEstavel}:contas:conta-mariana-1:transacoes";
    private const string FluxoDeRecursos = $"{Fixtures.BancoEstavel}:recursos:{Mariana}:recursos";

    private static readonly RecursoDaApi Conta = new("ACCOUNT", "conta-mariana-1", "AVAILABLE");

    private static async Task<AmbienteDaColeta> ComMarianaAsync(string conexao, string estado = EstadosDoConsentimento.Autorizado, DateTimeOffset? expiraEm = null)
    {
        var ambiente = new AmbienteDaColeta(conexao);
        await Indices.CriarAsync(ambiente.Banco, CancellationToken.None);
        await ambiente.Processador.ProcessarItemAsync(Fixtures.Json(Fixtures.Mariana(estado, expiraEm: expiraEm)), CancellationToken.None);
        return ambiente;
    }

    [Fact]
    public async Task O_authorised_ganha_o_fluxo_recursos_ja_vencido()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo);

        var fluxo = await ambiente.FluxoAsync(FluxoDeRecursos);

        Assert.Equal(EstadosDoFluxo.Ativo, fluxo["estado"].AsString);
        Assert.Equal(ambiente.Relogio.GetUtcNow().UtcDateTime, fluxo["proximoVencimento"].ToUniversalTime());
        Assert.Equal(0, fluxo["leaseNumero"].ToInt64());
    }

    [Fact]
    public async Task Aplicar_recursos_cria_o_fluxo_e_aplicar_de_novo_nao_duplica()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo);

        Assert.Equal(2, await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None));
        Assert.Equal(2, await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None));

        Assert.Equal(2, await ContarAsync(ambiente, Builders<BsonDocument>.Filter.Eq("consentId", Mariana)));
        var fluxo = await ambiente.FluxoAsync(Transacoes);
        Assert.True(fluxo["recursoDisponivel"].AsBoolean);
        Assert.Equal("P1D", fluxo["periodicidade"].AsString);
        var guardado = (await ambiente.ConsentimentoAsync(Mariana))!["recursos"].AsBsonArray;
        Assert.Equal("conta-mariana-1", Assert.Single(guardado)["resourceId"].AsString);
        Assert.Equal(-1, await ambiente.Aplicacao.AplicarAsync("urn:bancoestavel:NINGUEM", [Conta], CancellationToken.None));
    }

    [Fact]
    public async Task Um_recurso_que_some_ou_fica_indisponivel_sai_da_fila()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo);
        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None);

        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta with { Status = "TEMPORARILY_UNAVAILABLE" }], CancellationToken.None);
        Assert.False((await ambiente.FluxoAsync(Transacoes))["recursoDisponivel"].AsBoolean);

        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None);
        Assert.True((await ambiente.FluxoAsync(Transacoes))["recursoDisponivel"].AsBoolean);

        await ambiente.Aplicacao.AplicarAsync(Mariana, [], CancellationToken.None);
        var sumiu = await ambiente.FluxoAsync(Transacoes);
        Assert.False(sumiu["recursoDisponivel"].AsBoolean);
        Assert.Equal(EstadosDoFluxo.Ativo, sumiu["estado"].AsString);
        Assert.True((await ambiente.FluxoAsync(FluxoDeRecursos))["recursoDisponivel"].AsBoolean);
    }

    [Fact]
    public async Task A_revogacao_bloqueia_todos_os_fluxos_com_o_motivo()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo);
        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None);

        await ambiente.Processador.ProcessarItemAsync(Fixtures.Json(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado, Fixtures.Base.AddMinutes(5))), CancellationToken.None);

        foreach (var id in new[] { Transacoes, FluxoDeRecursos })
        {
            var fluxo = await ambiente.FluxoAsync(id);
            Assert.Equal(EstadosDoFluxo.Bloqueado, fluxo["estado"].AsString);
            Assert.Equal(MotivosDoFluxo.ConsentimentoRevogado, fluxo["motivo"].AsString);
            Assert.False(fluxo["consentimentoAutorizado"].AsBoolean);
        }
    }

    [Fact]
    public async Task Uma_versao_vencida_bloqueia_com_consentimento_vencido()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo, expiraEm: Fixtures.Base.AddDays(30));
        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None);

        await ambiente.Processador.ProcessarItemAsync(
            Fixtures.Json(Fixtures.Mariana(atualizadoEm: Fixtures.Base.AddMinutes(5), expiraEm: Fixtures.Base.AddMinutes(30))), CancellationToken.None);

        var fluxo = await ambiente.FluxoAsync(Transacoes);
        Assert.Equal(EstadosDoFluxo.Bloqueado, fluxo["estado"].AsString);
        Assert.Equal(MotivosDoFluxo.ConsentimentoVencido, fluxo["motivo"].AsString);
    }

    [Fact]
    public async Task Bloquear_vencidos_so_toca_ativos_e_desligados_vencidos()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo, expiraEm: Fixtures.Base.AddHours(2));
        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None);
        await ambiente.Fluxos.DesligarAsync("contas", "transacoes", CancellationToken.None);

        Assert.Equal(0, await ambiente.Fluxos.BloquearVencidosAsync(Fixtures.Base.AddHours(1), CancellationToken.None));
        Assert.Equal(2, await ambiente.Fluxos.BloquearVencidosAsync(Fixtures.Base.AddHours(3), CancellationToken.None));
        Assert.Equal(0, await ambiente.Fluxos.BloquearVencidosAsync(Fixtures.Base.AddHours(3), CancellationToken.None));
    }

    [Fact]
    public async Task Ligar_de_novo_nao_desbloqueia_um_bloqueado()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo);
        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None);
        await ambiente.Processador.ProcessarItemAsync(Fixtures.Json(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado, Fixtures.Base.AddMinutes(5))), CancellationToken.None);

        Assert.Equal(0, await ambiente.Fluxos.LigarAsync("contas", "transacoes", CancellationToken.None));
        Assert.Equal(0, await ambiente.Fluxos.DesligarAsync("contas", "transacoes", CancellationToken.None));
        Assert.Equal(EstadosDoFluxo.Bloqueado, (await ambiente.FluxoAsync(Transacoes))["estado"].AsString);
    }

    [Fact]
    public async Task A_contagem_periodica_soma_os_estados_e_os_vencidos_por_transmissora()
    {
        using var ambiente = await ComMarianaAsync(containers.ConexaoDoMongo);
        await ambiente.Processador.ProcessarItemAsync(Fixtures.Json(Fixtures.Carla(EstadosDoConsentimento.Rejeitado)), CancellationToken.None);
        await ambiente.Aplicacao.AplicarAsync(Mariana, [Conta], CancellationToken.None);

        var porEstado = await ambiente.Base.ContarPorEstadoAsync(CancellationToken.None);
        var vencidos = await ambiente.Fluxos.VencidosPorTransmissoraAsync(ambiente.Relogio.GetUtcNow(), CancellationToken.None);
        await new OpenFinance.Coletor.Coleta.ContagemPeriodica(
            ambiente.Base, ambiente.Fluxos, ambiente.Metricas, ambiente.Relogio, Microsoft.Extensions.Logging.Abstractions.NullLogger<OpenFinance.Coletor.Coleta.ContagemPeriodica>.Instance)
            .ContarAsync(CancellationToken.None);

        Assert.Equal(1, porEstado[EstadosDoConsentimento.Autorizado]);
        Assert.Equal(1, porEstado[EstadosDoConsentimento.Rejeitado]);
        Assert.Equal(2, vencidos[Fixtures.BancoEstavel]);
        Assert.Empty(await ambiente.Fluxos.VencidosPorTransmissoraAsync(ambiente.Relogio.GetUtcNow().AddDays(-1), CancellationToken.None));
    }

    private static Task<long> ContarAsync(AmbienteDaColeta ambiente, FilterDefinition<BsonDocument> filtro) =>
        ambiente.Colecao(ColecoesDaColeta.Fluxos).CountDocumentsAsync(filtro);
}
