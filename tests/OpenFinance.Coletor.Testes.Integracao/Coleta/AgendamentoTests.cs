using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>Claim, lease e laços por transmissora contra o MongoDB do Testcontainers (T045, T046, T052, SC-001, SC-002, SC-005).</summary>
public sealed class AgendamentoTests(ContainersFixture containers) : IDisposable
{
    private const string Estavel = Fixtures.BancoEstavel;
    private const string Lento = Fixtures.BancoLento;

    private static readonly string[] Instancias = ["a", "b", "c"];

    private readonly IMongoDatabase _banco = new MongoClient(containers.ConexaoDoMongo).GetDatabase($"agendamento-{Guid.NewGuid():N}");
    private readonly Medidas _medidas = new();

    public void Dispose()
    {
        _banco.Client.DropDatabase(_banco.DatabaseNamespace.DatabaseName);
        _medidas.Dispose();
    }

    private RepositorioDeFluxosMongo Repositorio() => new(_banco);

    private async Task VencidosAsync(string transmissora, int quantidade, string estado = EstadosDoFluxo.Ativo, DateTimeOffset? expiraEm = null, string prefixo = "r")
    {
        await Indices.CriarAsync(_banco, CancellationToken.None);
        var fluxos = Enumerable.Range(0, quantidade).Select(i => new FluxoDesejado
        {
            Transmissora = transmissora,
            ConsentId = $"c-{prefixo}-{i}",
            Familia = Familias.Contas,
            ResourceId = $"{prefixo}-{i}",
            Fluxo = "transacoes",
            Estado = estado,
            ConsentimentoAutorizado = true,
            ExpiraEm = expiraEm,
            RecursoDisponivel = true,
            Periodicidade = "P1D",
        }).ToList();
        for (var i = 0; i < fluxos.Count; i += 1000)
        {
            await Repositorio().GarantirAsync(fluxos.Skip(i).Take(1000).ToList(), DateTimeOffset.UtcNow.AddSeconds(-1), CancellationToken.None);
        }
    }

    private LacoDaTransmissora Laco(string transmissora, IExecucaoDeFluxo execucao, string instancia, RegrasDoAgendamento? regras = null, MetricasDaColeta? metricas = null) =>
        new(transmissora, Repositorio(), execucao, regras ?? new RegrasDoAgendamento { Espera = TimeSpan.FromMilliseconds(100) }, new IdentidadeDaInstancia(instancia), metricas ?? new MetricasDaColeta(), TimeProvider.System, NullLogger.Instance);

    [Fact(Timeout = 300_000)]
    public async Task Tres_instancias_e_dez_mil_fluxos_cada_fluxo_com_uma_so_instancia()
    {
        await VencidosAsync(Estavel, 10_000);
        var execucao = new ExecucaoFalsa();
        using var parar = new CancellationTokenSource();
        var lacos = Instancias.Select(i => Laco(Estavel, execucao, i, new RegrasDoAgendamento { Espera = TimeSpan.FromMilliseconds(100), Concorrencia = 16 }).RodarAsync(parar.Token)).ToList();

        var limite = Stopwatch.StartNew();
        while (execucao.Execucoes.Count < 10_000)
        {
            Assert.True(limite.Elapsed < TimeSpan.FromMinutes(4), $"só {execucao.Execucoes.Count} fluxos executados.");
            await Task.Delay(200);
        }

        await Task.Delay(500);
        await parar.CancelAsync();
        await Task.WhenAll(lacos);

        Assert.Equal(10_000, execucao.Execucoes.Count);
        Assert.Equal(10_000, execucao.Execucoes.Select(e => e.Fluxo.Id).Distinct().Count());
        Assert.Equal(3, execucao.Execucoes.Select(e => e.Fluxo.LeaseDono.Split(':')[0]).Distinct().Count());
    }

    [Fact]
    public async Task Dois_claims_simultaneos_sobre_cem_fluxos_nao_se_cruzam()
    {
        await VencidosAsync(Estavel, 100);
        var agora = DateTimeOffset.UtcNow;

        var pegos = await Task.WhenAll(
            Task.Run(() => Repositorio().PegarAsync(Estavel, 50, "a", agora, agora.AddMinutes(2), CancellationToken.None)),
            Task.Run(() => Repositorio().PegarAsync(Estavel, 50, "b", agora, agora.AddMinutes(2), CancellationToken.None)));

        Assert.Equal(50, pegos[0].Count);
        Assert.Equal(50, pegos[1].Count);
        Assert.Empty(pegos[0].Select(f => f.Id).Intersect(pegos[1].Select(f => f.Id)));
        Assert.Empty(await Repositorio().PegarAsync(Estavel, 50, "c", agora, agora.AddMinutes(2), CancellationToken.None));
    }

    [Fact]
    public async Task A_instancia_que_cai_devolve_o_fluxo_e_a_gravacao_atrasada_e_recusada()
    {
        await VencidosAsync(Estavel, 1);
        var agora = DateTimeOffset.UtcNow;
        var antiga = Assert.Single(await Repositorio().PegarAsync(Estavel, 50, "antiga", agora, agora.AddSeconds(2), CancellationToken.None));
        Assert.Empty(await Repositorio().PegarAsync(Estavel, 50, "nova", agora.AddSeconds(1), agora.AddMinutes(2), CancellationToken.None));

        var nova = Assert.Single(await Repositorio().PegarAsync(Estavel, 50, "nova", agora.AddSeconds(2), agora.AddMinutes(2), CancellationToken.None));

        Assert.Equal(antiga.LeaseNumero + 1, nova.LeaseNumero);
        Assert.False(await Repositorio().GravarResultadoAsync(antiga, new ResultadoDaExecucao("sucesso"), agora.AddSeconds(3), CancellationToken.None));
        Assert.Equal([antiga.Id], (await Repositorio().RenovarAsync([antiga], agora, CancellationToken.None)).ToList());
        Assert.True(await Repositorio().GravarResultadoAsync(nova, new ResultadoDaExecucao("sucesso"), agora.AddSeconds(3), CancellationToken.None));

        var fluxo = await _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).Find(Builders<BsonDocument>.Filter.Eq("_id", nova.Id)).FirstAsync();
        Assert.True(fluxo["leaseAte"].IsBsonNull);
        Assert.Equal(agora.AddSeconds(3).AddDays(1).UtcDateTime, fluxo["proximoVencimento"].ToUniversalTime(), TimeSpan.FromMilliseconds(1));
        Assert.Equal("sucesso", fluxo["ultimoDesfecho"].AsString);
    }

    [Fact(Timeout = 60_000)]
    public async Task Um_laco_que_cai_devolve_o_fluxo_em_pouco_mais_que_o_lease()
    {
        await VencidosAsync(Estavel, 1);
        var regras = new RegrasDoAgendamento { Lease = TimeSpan.FromSeconds(4), Renovacao = TimeSpan.FromSeconds(1), Espera = TimeSpan.FromMilliseconds(100) };
        var travada = new ExecucaoFalsa();
        travada.Atrasar(Estavel, TimeSpan.FromMinutes(5));
        using (var cair = new CancellationTokenSource())
        {
            var antiga = Laco(Estavel, travada, "antiga", regras).RodarAsync(cair.Token);
            await Task.Delay(TimeSpan.FromSeconds(2));
            var caiuEm = Stopwatch.StartNew();
            await cair.CancelAsync();
            await antiga;

            var execucao = new ExecucaoFalsa();
            using var parar = new CancellationTokenSource();
            var nova = Laco(Estavel, execucao, "nova", regras).RodarAsync(parar.Token);
            while (execucao.Execucoes.IsEmpty)
            {
                await Task.Delay(50);
            }

            Assert.True(caiuEm.Elapsed <= regras.Lease + TimeSpan.FromSeconds(3), $"o fluxo voltou em {caiuEm.Elapsed} (SC-002).");
            await parar.CancelAsync();
            await nova;
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task O_lease_e_renovado_enquanto_o_worker_trabalha_e_a_posse_perdida_cancela()
    {
        await VencidosAsync(Estavel, 1);
        var regras = new RegrasDoAgendamento { Lease = TimeSpan.FromSeconds(2), Renovacao = TimeSpan.FromMilliseconds(500), Espera = TimeSpan.FromMilliseconds(100) };
        var execucao = new ExecucaoFalsa();
        execucao.Atrasar(Estavel, TimeSpan.FromMinutes(5));
        var metricas = new MetricasDaColeta(_medidas.Fabrica);
        using var parar = new CancellationTokenSource();
        var laco = Laco(Estavel, execucao, "a", regras, metricas).CicloAsync(parar.Token);

        // Três vezes o lease trabalhando: ninguém mais consegue pegar o fluxo.
        await Task.Delay(TimeSpan.FromSeconds(6));
        var agora = DateTimeOffset.UtcNow;
        Assert.Empty(await Repositorio().PegarAsync(Estavel, 50, "b", agora, agora.AddMinutes(2), CancellationToken.None));
        Assert.True(_medidas.Soma("coletor.leases.renovados") >= 8);

        // Outra instância rouba a posse: a renovação seguinte cancela a execução.
        await _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).UpdateOneAsync(
            FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Inc("leaseNumero", 1L).Set("leaseDono", "b"));
        Assert.Equal(1, await laco.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Empty(execucao.Execucoes);
        Assert.Equal(1, _medidas.Soma("coletor.leases.perdidos"));
    }

    [Fact]
    public async Task A_gravacao_depois_do_bloqueio_nao_desbloqueia()
    {
        await VencidosAsync(Estavel, 1);
        var agora = DateTimeOffset.UtcNow;
        var pego = Assert.Single(await Repositorio().PegarAsync(Estavel, 50, "a", agora, agora.AddMinutes(2), CancellationToken.None));
        var revogado = LeituraDoConsentimento.LerObjeto(
            Fixtures.Json(Fixtures.Objeto(pego.ConsentId, Estavel, "https://api.bancoestavel.exemplo", Fixtures.DocumentoDeJoao, EstadosDoConsentimento.Rejeitado, Fixtures.Base, null, false)),
            Fixtures.Pseudonimizacao()).Consentimento!;
        await Repositorio().AtualizarConsentimentoAsync(revogado, agora, CancellationToken.None);

        Assert.True(await Repositorio().GravarResultadoAsync(pego, new ResultadoDaExecucao("sucesso"), agora, CancellationToken.None));

        var fluxo = await _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).Find(FilterDefinition<BsonDocument>.Empty).FirstAsync();
        Assert.Equal(EstadosDoFluxo.Bloqueado, fluxo["estado"].AsString);
    }

    [Theory]
    [InlineData(EstadosDoFluxo.Bloqueado)]
    [InlineData(EstadosDoFluxo.EmQuarentena)]
    [InlineData(EstadosDoFluxo.Desligado)]
    public async Task Fluxo_fora_de_acao_nao_entra_no_claim(string estado)
    {
        await VencidosAsync(Estavel, 3, estado);
        var agora = DateTimeOffset.UtcNow;

        Assert.Empty(await Repositorio().PegarAsync(Estavel, 50, "a", agora, agora.AddMinutes(2), CancellationToken.None));
    }

    [Fact]
    public async Task Consentimento_vencido_nao_entra_no_claim_mesmo_antes_da_conferencia()
    {
        await VencidosAsync(Estavel, 3, expiraEm: DateTimeOffset.UtcNow.AddMinutes(-1));
        var agora = DateTimeOffset.UtcNow;

        Assert.Empty(await Repositorio().PegarAsync(Estavel, 50, "a", agora, agora.AddMinutes(2), CancellationToken.None));
    }

    [Fact(Timeout = 120_000)]
    public async Task Uma_transmissora_lenta_nao_segura_as_outras()
    {
        await VencidosAsync(Lento, 8, prefixo: "lento");
        var execucao = new ExecucaoFalsa();
        execucao.Atrasar(Lento, TimeSpan.FromSeconds(10));
        using var parar = new CancellationTokenSource();
        var regras = new RegrasDoAgendamento { Espera = TimeSpan.FromMilliseconds(200), Supervisao = TimeSpan.FromMilliseconds(500) };
        using var supervisor = new Supervisor(Repositorio(), execucao, regras, new IdentidadeDaInstancia("a"), new MetricasDaColeta(), TimeProvider.System, NullLoggerFactory.Instance);
        await supervisor.StartAsync(parar.Token);
        await Task.Delay(TimeSpan.FromSeconds(1));

        // O Banco Estável aparece com o Banco Lento ocupado: ganha laço no ciclo seguinte e roda no ritmo.
        await VencidosAsync(Estavel, 20, prefixo: "estavel");
        var venceuEm = DateTimeOffset.UtcNow;
        var limite = Stopwatch.StartNew();
        while (execucao.Execucoes.Count(e => e.Fluxo.Transmissora == Estavel) < 20)
        {
            Assert.True(limite.Elapsed < TimeSpan.FromSeconds(15), "os fluxos do Banco Estável não andaram.");
            await Task.Delay(100);
        }

        var estavel = execucao.Execucoes.Where(e => e.Fluxo.Transmissora == Estavel).ToList();
        Assert.All(estavel, e => Assert.True(e.Inicio - venceuEm <= TimeSpan.FromSeconds(10), $"um fluxo do Banco Estável começou {e.Inicio - venceuEm} depois do vencimento (SC-005)."));
        Assert.Contains(Estavel, supervisor.Transmissoras);
        Assert.Contains(Lento, supervisor.Transmissoras);

        await parar.CancelAsync();
        await supervisor.StopAsync(CancellationToken.None);
    }
}
