using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>O consumo dos eventos de consentimento com o Redpanda e o MongoDB do Testcontainers (T019, FR-001, FR-004).</summary>
public sealed class ConsumoDeEventosTests(ContainersFixture containers, RedpandaFixture redpanda) : IClassFixture<RedpandaFixture>
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task O_evento_e_gravado_com_pseudonimo_e_o_invalido_e_descartado_sem_parar_o_consumo()
    {
        var topico = NovoTopico();
        var logs = new LogsEmMemoria();
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo, logs: logs);
        await redpanda.PublicarAsync(topico, [
            ("x", Encoding.UTF8.GetBytes("isto não é json")),
            ("urn:bancoestavel:JOAO0001", Bytes(Fixtures.Evento(SemCampo(Fixtures.Joao(), "serverOrgId")))),
            ("urn:bancoestavel:MARIANA01", Bytes(Fixtures.Evento(Fixtures.Mariana(), "consentimento.criado"))),
        ]);

        await using (await ConsumirAsync(ambiente, topico, logs))
        {
            await Esperar(async () => await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01") is not null);
        }

        var documento = (await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!;
        Assert.Equal(64, documento["documentHash"].AsString.Length);
        Assert.Null(await ambiente.ConsentimentoAsync("urn:bancoestavel:JOAO0001"));
        Assert.Equal(2, logs.Linhas.Count(l => l.Contains("Consentimentos.EventoInvalido", StringComparison.Ordinal)));
        Assert.Contains(logs.Linhas, l => l.Contains("campo serverOrgId", StringComparison.Ordinal));
        Assert.DoesNotContain(Fixtures.DocumentoDeMariana, logs.Tudo, StringComparison.Ordinal);
        Assert.DoesNotContain(Fixtures.DocumentoDeJoao, logs.Tudo, StringComparison.Ordinal);
        Assert.DoesNotContain(Fixtures.ContaDeMariana, documento.ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uma_revogacao_publicada_bloqueia_os_fluxos_em_ate_dez_segundos()
    {
        var topico = NovoTopico();
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        await Indices.CriarAsync(ambiente.Banco, CancellationToken.None);
        await ambiente.Fluxos.GarantirAsync([Fluxo()], ambiente.Relogio.GetUtcNow(), CancellationToken.None);
        await using var consumo = await ConsumirAsync(ambiente, topico);

        var envio = Stopwatch.StartNew();
        await redpanda.PublicarAsync(topico, [
            ("urn:bancoestavel:MARIANA01", Bytes(Fixtures.Evento(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado), "consentimento.revogado"))),
        ]);
        await Esperar(async () => (await ambiente.FluxoAsync(Fluxo().Id))["estado"].AsString == EstadosDoFluxo.Bloqueado);

        Assert.True(envio.Elapsed <= TimeSpan.FromSeconds(10), $"a revogação levou {envio.Elapsed} para bloquear o fluxo (SC-003).");
        Assert.Equal(MotivosDoFluxo.ConsentimentoRevogado, (await ambiente.FluxoAsync(Fluxo().Id))["motivo"].AsString);
    }

    [Fact]
    public async Task O_mesmo_evento_duas_vezes_nao_muda_nada()
    {
        var topico = NovoTopico();
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        var evento = Bytes(Fixtures.Evento(Fixtures.Mariana()));
        await redpanda.PublicarAsync(topico, [("urn:bancoestavel:MARIANA01", evento), ("urn:bancoestavel:MARIANA01", evento)]);

        await using (await ConsumirAsync(ambiente, topico))
        {
            await Esperar(() => Task.FromResult(Lidos(ambiente, "sem_mudanca") >= 1));
        }

        Assert.Equal(1, await ambiente.Colecao(ColecoesDaColeta.Consentimentos).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
    }

    [Fact]
    public async Task Uma_gravacao_que_falha_nao_conclui_o_evento_e_e_tentada_de_novo()
    {
        var topico = NovoTopico();
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        var instavel = new BaseInstavel(ambiente.Base, falhas: 2);
        var processador = new ProcessadorDeConsentimento(
            Fixtures.Pseudonimizacao(), instavel, ambiente.Fluxos, ambiente.Configuracao, ambiente.Metricas, ambiente.Relogio, ambiente.Logs.CreateLogger<ProcessadorDeConsentimento>());
        await redpanda.PublicarAsync(topico, [("urn:bancoestavel:MARIANA01", Bytes(Fixtures.Evento(Fixtures.Mariana())))]);

        await using (await ConsumirAsync(ambiente, topico, processador: processador))
        {
            await Esperar(async () => await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01") is not null);
        }

        Assert.Equal(3, instavel.Chamadas);
    }

    private static FluxoDesejado Fluxo() => new()
    {
        Transmissora = Fixtures.BancoEstavel,
        ConsentId = "urn:bancoestavel:MARIANA01",
        Familia = "contas",
        ResourceId = "conta-mariana-1",
        Fluxo = "transacoes",
        Estado = EstadosDoFluxo.Ativo,
        ConsentimentoAutorizado = true,
        RecursoDisponivel = true,
        Periodicidade = "P1D",
    };

    private static string NovoTopico() => $"consentimentos-{Guid.NewGuid():N}";

    private static byte[] Bytes(JsonNode no) => Encoding.UTF8.GetBytes(no.ToJsonString());

    private static JsonObject SemCampo(JsonObject objeto, string campo)
    {
        objeto.Remove(campo);
        return objeto;
    }

    private static long Lidos(AmbienteDaColeta ambiente, string resultado) => (long)ambiente.Medidas.Soma("coletor.consentimentos.versoes", ("resultado", resultado));

    private async Task<ConsumoEmExecucao> ConsumirAsync(
        AmbienteDaColeta ambiente, string topico, LogsEmMemoria? logs = null, ProcessadorDeConsentimento? processador = null)
    {
        var fabrica = (Microsoft.Extensions.Logging.ILoggerFactory?)logs ?? ambiente.Logs;
        var fonte = new FonteKafka(
            new OpcoesDoKafka { Servidores = redpanda.Servidores },
            new OpenFinance.Coletor.Coleta.OpcoesDosConsentimentos { Topico = topico, Grupo = $"teste-{Guid.NewGuid():N}" },
            ambiente.Metricas,
            fabrica.CreateLogger<FonteKafka>());
        var consumo = new ConsumoDeEventos(
            fonte,
            processador ?? new ProcessadorDeConsentimento(
                Fixtures.Pseudonimizacao(), ambiente.Base, ambiente.Fluxos, ambiente.Configuracao, ambiente.Metricas, ambiente.Relogio, fabrica.CreateLogger<ProcessadorDeConsentimento>()),
            ambiente.Metricas,
            TimeProvider.System,
            fabrica.CreateLogger<ConsumoDeEventos>());
        await consumo.StartAsync(CancellationToken.None);
        return new ConsumoEmExecucao(consumo);
    }

    private static async Task Esperar(Func<Task<bool>> condicao)
    {
        var limite = Stopwatch.StartNew();
        while (!await condicao())
        {
            Assert.True(limite.Elapsed < Prazo, "a condição não aconteceu no prazo.");
            await Task.Delay(100);
        }
    }

    private sealed class ConsumoEmExecucao(ConsumoDeEventos consumo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await consumo.StopAsync(CancellationToken.None);
            consumo.Dispose();
        }
    }

    /// <summary>Falha as primeiras gravações, como um MongoDB fora do ar.</summary>
    private sealed class BaseInstavel(IBaseDeConsentimentos real, int falhas) : IBaseDeConsentimentos
    {
        private int _chamadas;

        public int Chamadas => Volatile.Read(ref _chamadas);

        public Task<ResultadoDaGravacao> GravarAsync(Consentimento consentimento, DateTimeOffset gravadoEm, CancellationToken cancellationToken) =>
            Interlocked.Increment(ref _chamadas) <= falhas
                ? throw new MongoConnectionException(new MongoDB.Driver.Core.Connections.ConnectionId(new MongoDB.Driver.Core.Servers.ServerId(new MongoDB.Driver.Core.Clusters.ClusterId(), new System.Net.DnsEndPoint("mongodb", 27017))), "fora do ar")
                : real.GravarAsync(consentimento, gravadoEm, cancellationToken);

        public Task MarcarConferidosAsync(IReadOnlyCollection<string> consentIds, DateTimeOffset conferidoEm, CancellationToken cancellationToken) =>
            real.MarcarConferidosAsync(consentIds, conferidoEm, cancellationToken);

        public Task<IReadOnlyList<string>> AtivosNaoConferidosDesdeAsync(DateTimeOffset inicio, CancellationToken cancellationToken) =>
            real.AtivosNaoConferidosDesdeAsync(inicio, cancellationToken);

        public Task<bool> VaziaAsync(CancellationToken cancellationToken) => real.VaziaAsync(cancellationToken);

        public Task<Consentimento?> ObterAsync(string consentId, CancellationToken cancellationToken) => real.ObterAsync(consentId, cancellationToken);

        public Task GravarRecursosAsync(string consentId, IReadOnlyList<OpenFinance.Coletor.Dominio.Fluxos.RecursoDaApi> recursos, CancellationToken cancellationToken) =>
            real.GravarRecursosAsync(consentId, recursos, cancellationToken);

        public Task<IReadOnlyList<(Consentimento Consentimento, IReadOnlyList<OpenFinance.Coletor.Dominio.Fluxos.RecursoDaApi> Recursos)>> ComRecursosDaFamiliaAsync(
            IReadOnlyCollection<string> tipos, string? depoisDe, int limite, CancellationToken cancellationToken) =>
            real.ComRecursosDaFamiliaAsync(tipos, depoisDe, limite, cancellationToken);

        public Task<IReadOnlyDictionary<string, long>> ContarPorEstadoAsync(CancellationToken cancellationToken) => real.ContarPorEstadoAsync(cancellationToken);

        public Task<bool> HaPseudonimoDeOutraVersaoAsync(string versaoAtiva, CancellationToken cancellationToken) =>
            real.HaPseudonimoDeOutraVersaoAsync(versaoAtiva, cancellationToken);
    }
}
