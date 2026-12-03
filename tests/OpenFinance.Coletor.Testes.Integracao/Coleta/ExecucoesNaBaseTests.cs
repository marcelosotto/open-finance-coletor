using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A tabela de execuções da base de transações no ClickHouse: a gravação e as leituras do zoom dos erros (RN95, RN96, ADR-012).</summary>
public sealed class ExecucoesNaBaseTests(ClickHouseFixture clickhouse) : IClassFixture<ClickHouseFixture>
{
    private const string Delta = "dddddddd-0000-4000-8000-000000000001";
    private const string Gama = "dddddddd-0000-4000-8000-000000000002";
    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";

    private static ExecucaoRegistrada Execucao(string org, DateTimeOffset em, string desfecho, string? codigo, string fluxoId = "f-1", ChamadaQueFalhou? chamada = null) =>
        new(em, fluxoId, org, "contas", "transacoes", Transacoes, "c-1", "conta-1", desfecho, codigo, PoliticaDeDesfecho.ContaFalha(desfecho), chamada?.CorrelationId ?? "corr", chamada);

    private static ChamadaQueFalhou Chamada(int? status, string correlationId, string? corpo) =>
        new("GET", "/open-banking/accounts/v2/accounts/conta-1/transactions?page-size=1000", Transacoes, status, status is null, "fapi-1", null, correlationId, 3, DateTimeOffset.UtcNow, 120, ["INTERNAL_ERROR"], corpo, false, corpo is null ? "sem_resposta" : null);

    [Fact]
    public async Task Grava_as_execucoes_e_le_os_grupos_a_serie_e_a_ultima_falha()
    {
        var ct = TestContext.Current.CancellationToken;
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = clickhouse.Url, Usuario = "coletor", Senha = "coletor-local", Banco = $"t{Guid.NewGuid():N}", RetencaoDasExecucoesEmDias = 30 };
        using var medidas = new Medidas();
        using var metricas = new MetricasDaColeta(medidas.Fabrica);
        using var cliente = new HttpClient();
        var baseDeTransacoes = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, Microsoft.Extensions.Logging.Abstractions.NullLogger<BaseDeTransacoesClickHouse>.Instance);
        await baseDeTransacoes.CriarAsync(ct);
        var agora = DateTimeOffset.UtcNow;
        var hora = PainelDeErros.Hora(agora);
        const string envelope = """{"errors":[{"code":"INTERNAL_ERROR","title":"Erro","detail":"Falha simulada"}]}""";

        await baseDeTransacoes.GravarExecucaoAsync(Execucao(Delta, agora.AddMinutes(-2), "falha_transitoria", "500", chamada: Chamada(500, "corr-nova", envelope)), ct);
        await baseDeTransacoes.GravarExecucaoAsync(Execucao(Delta, agora.AddMinutes(-20), "falha_transitoria", "500", chamada: Chamada(null, "corr-velha", null)), ct);
        await baseDeTransacoes.GravarExecucaoAsync(Execucao(Delta, agora.AddMinutes(-1), "sucesso", null), ct);
        await baseDeTransacoes.GravarExecucaoAsync(Execucao(Delta, hora.AddHours(-2).AddMinutes(1), "falha_transitoria", "500", fluxoId: "f-2"), ct);
        await baseDeTransacoes.GravarExecucaoAsync(Execucao(Gama, agora.AddMinutes(-5), "timeout", "timeout", fluxoId: "f-3"), ct);

        var grupos = await baseDeTransacoes.AgruparAsync(Delta, agora.AddHours(-1), agora.AddSeconds(1), ct);
        var o500 = Assert.Single(grupos, g => g.Chave.Codigo == "500");
        Assert.Equal(2, o500.Quantidade);
        Assert.Equal(Transacoes, o500.Chave.Endpoint);
        Assert.Equal(agora.AddMinutes(-2).ToUnixTimeMilliseconds(), o500.UltimaEm.ToUnixTimeMilliseconds());
        var sucesso = Assert.Single(grupos, g => g.Chave.Desfecho == "sucesso");
        Assert.Null(sucesso.Chave.Codigo);
        Assert.Equal(3, (await baseDeTransacoes.AgruparAsync(null, agora.AddHours(-1), agora.AddSeconds(1), ct)).Count);

        var serie = await baseDeTransacoes.SerieAsync(new FiltroDosErros(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500"), hora.AddHours(-2), agora.AddSeconds(1), ct);
        Assert.Equal(hora.AddHours(-2), serie.Horas[0].Hora);
        Assert.Equal(1, serie.Horas[0].Ocorrencias);
        Assert.Equal(3, serie.Horas.Sum(h => h.Ocorrencias));
        Assert.Equal(4, serie.Horas.Sum(h => h.Coletas));
        Assert.Equal(3, serie.Horas.Sum(h => h.ComFalha));
        Assert.Equal(agora.AddMinutes(-2).ToUnixTimeMilliseconds(), serie.UltimaEm!.Value.ToUnixTimeMilliseconds());
        var semErro = await baseDeTransacoes.SerieAsync(new FiltroDosErros(Delta, Codigo: "429"), hora.AddHours(-2), agora.AddSeconds(1), ct);
        Assert.Null(semErro.UltimaEm);

        var falha = await baseDeTransacoes.UltimaFalhaAsync(new ChaveDoFluxo("f-1", Delta, "contas", "transacoes"), ct);
        Assert.Equal("500", falha!.Codigo);
        var chamada = falha.Chamada!;
        Assert.Equal(500, chamada.Status);
        Assert.Equal("corr-nova", chamada.CorrelationId);
        Assert.Equal(envelope, chamada.Corpo);
        Assert.Equal(["INTERNAL_ERROR"], chamada.ErrosOficiais);
        Assert.Equal(120, chamada.DuracaoMs);
        Assert.Null(chamada.MotivoSemCorpo);
        var semChamada = await baseDeTransacoes.UltimaFalhaAsync(new ChaveDoFluxo("f-2", Delta, "contas", "transacoes"), ct);
        Assert.Null(semChamada!.Chamada);
        Assert.Null(await baseDeTransacoes.UltimaFalhaAsync(new ChaveDoFluxo("nao-existe", Delta, "contas", "transacoes"), ct));
        Assert.Equal(0, medidas.Total("coletor.coleta.base_de_transacoes", ("resultado", "execucao_falha")));
    }

    [Fact]
    public async Task Sem_resposta_a_chamada_volta_sem_status_nem_corpo()
    {
        var ct = TestContext.Current.CancellationToken;
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = clickhouse.Url, Usuario = "coletor", Senha = "coletor-local", Banco = $"t{Guid.NewGuid():N}" };
        using var metricas = new MetricasDaColeta();
        using var cliente = new HttpClient();
        var baseDeTransacoes = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, Microsoft.Extensions.Logging.Abstractions.NullLogger<BaseDeTransacoesClickHouse>.Instance);
        await baseDeTransacoes.CriarAsync(ct);
        await baseDeTransacoes.GravarExecucaoAsync(Execucao(Delta, DateTimeOffset.UtcNow, "timeout", "timeout", chamada: Chamada(null, "corr-t", null) with { DuracaoMs = null, FapiRecebido = "outro" }), ct);

        var chamada = (await baseDeTransacoes.UltimaFalhaAsync(new ChaveDoFluxo("f-1", Delta, "contas", "transacoes"), ct))!.Chamada!;

        Assert.Null(chamada.Status);
        Assert.True(chamada.Timeout);
        Assert.Null(chamada.Corpo);
        Assert.Null(chamada.DuracaoMs);
        Assert.Equal("outro", chamada.FapiRecebido);
        Assert.Equal("sem_resposta", chamada.MotivoSemCorpo);
    }

    [Fact]
    public async Task Com_o_clickhouse_fora_a_gravacao_da_execucao_conta_e_nao_lanca()
    {
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = new Uri("http://127.0.0.1:1/"), Banco = "t" };
        using var medidas = new Medidas();
        using var metricas = new MetricasDaColeta(medidas.Fabrica);
        using var cliente = new HttpClient();
        var baseDeTransacoes = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, Microsoft.Extensions.Logging.Abstractions.NullLogger<BaseDeTransacoesClickHouse>.Instance);

        await baseDeTransacoes.GravarExecucaoAsync(Execucao(Delta, DateTimeOffset.UtcNow, "sucesso", null), TestContext.Current.CancellationToken);

        Assert.Equal(1, medidas.Total("coletor.coleta.base_de_transacoes", ("resultado", "execucao_falha")));
    }

    [Fact]
    public async Task A_base_desligada_nao_grava_nem_le()
    {
        var desligada = new BaseDeTransacoesDesligada();
        var ct = TestContext.Current.CancellationToken;

        await desligada.GravarExecucaoAsync(Execucao(Delta, DateTimeOffset.UtcNow, "sucesso", null), ct);

        Assert.False(((ILeituraDasExecucoes)desligada).Ligada);
        Assert.Empty(await desligada.AgruparAsync(null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, ct));
        Assert.Empty((await desligada.SerieAsync(new FiltroDosErros(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, ct)).Horas);
        Assert.Null(await desligada.UltimaFalhaAsync(new ChaveDoFluxo("f", Delta, "contas", "transacoes"), ct));
    }
}
