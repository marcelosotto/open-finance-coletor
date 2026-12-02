using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Operacao;

/// <summary>O payload da última coleta de um fluxo, lido da base de transações pela API (RN47a, ADR-004).</summary>
public sealed class RegistrosDoFluxoTests(ContainersFixture containers, ClickHouseFixture clickhouse) : IClassFixture<ClickHouseFixture>
{
    private const string Recurso = "urn:hml:p-c0x0";
    private static readonly string FluxoId = $"{AmbienteDaApi.BancoEstavel}:cartao:{Recurso}:faturas";

    private Dictionary<string, string?> Ligada(string banco, Uri? url = null) => new()
    {
        ["Coletor:BaseDeTransacoes:Ligada"] = "true",
        ["Coletor:BaseDeTransacoes:Url"] = (url ?? clickhouse.Url).ToString(),
        ["Coletor:BaseDeTransacoes:Usuario"] = "coletor",
        ["Coletor:BaseDeTransacoes:Senha"] = "coletor-local",
        ["Coletor:BaseDeTransacoes:Banco"] = banco,
    };

    private static Task FluxoDoCartaoAsync(AmbienteDaApi ambiente) =>
        ambiente.FluxoAsync(FluxoId, AmbienteDaApi.BancoEstavel, "c-1", "ativo", familia: "cartao", extras: new BsonDocument { ["resourceId"] = Recurso, ["fluxo"] = "faturas" });

    private static PaginaColetada Fatura(string correlationId, int pagina, DateTimeOffset em, string resourceId = Recurso) =>
        new(AmbienteDaApi.BancoEstavel, "cartao", "faturas", resourceId, "hash-do-cliente-que-nao-sai", "local-1", correlationId, pagina, em,
            Encoding.UTF8.GetBytes($$$"""{"data":[{"billId":"{{{correlationId}}}-{{{pagina}}}-a","valor":{"amount":"10.00"}},{"billId":"{{{correlationId}}}-{{{pagina}}}-b"}]}"""));

    [Fact]
    public async Task Traz_os_registros_da_ultima_coleta_pela_pagina_e_ignora_a_mais_antiga()
    {
        var ct = TestContext.Current.CancellationToken;
        var banco = $"t{Guid.NewGuid():N}";
        await using var ambiente = new AmbienteDaApi(containers, Ligada(banco));
        await FluxoDoCartaoAsync(ambiente);
        var agora = new DateTimeOffset(2026, 12, 2, 14, 22, 47, 578, TimeSpan.Zero);
        using (var cliente = new HttpClient())
        using (var metricas = new MetricasDaColeta())
        {
            var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = clickhouse.Url, Usuario = "coletor", Senha = "coletor-local", Banco = banco };
            var gravacao = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, NullLogger<BaseDeTransacoesClickHouse>.Instance);
            await gravacao.CriarAsync(ct);
            await gravacao.GravarAsync(Fatura("corr-antiga", 1, agora.AddDays(-1)), ct);
            await gravacao.GravarAsync(Fatura("corr-nova", 2, agora), ct);
            await gravacao.GravarAsync(Fatura("corr-nova", 1, agora.AddSeconds(-2)), ct);
            await gravacao.GravarAsync(Fatura("corr-de-outro-recurso", 1, agora.AddHours(1), "urn:hml:outro"), ct);
        }

        var resposta = await ambiente.GetAsync($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}&limite=3");
        var texto = await resposta.Resposta.Content.ReadAsStringAsync(ct);

        Assert.Equal(200, resposta.Status);
        var corpo = resposta.Corpo!;
        Assert.Equal(FluxoId, corpo["fluxoId"]!.GetValue<string>());
        Assert.Equal(AmbienteDaApi.BancoEstavel, corpo["transmissora"]!.GetValue<string>());
        Assert.Equal("cartao", corpo["familia"]!.GetValue<string>());
        Assert.Equal("faturas", corpo["fluxo"]!.GetValue<string>());
        Assert.Equal(Recurso, corpo["resourceId"]!.GetValue<string>());
        Assert.Equal("2026-12-02T14:22:47.578Z", corpo["coletadoEm"]!.GetValue<string>());
        Assert.Equal("corr-nova", corpo["correlationId"]!.GetValue<string>());
        Assert.Equal(4, corpo["total"]!.GetValue<int>());
        var registros = corpo["registros"]!.AsArray();
        Assert.Equal([1, 1, 2], registros.Select(r => r!["pagina"]!.GetValue<int>()));
        Assert.All(registros, r => Assert.StartsWith("corr-nova-", r!["registro"]!["billId"]!.GetValue<string>(), StringComparison.Ordinal));
        Assert.Contains(registros, r => r!["registro"]!["valor"]?["amount"]?.GetValue<string>() == "10.00");
        Assert.DoesNotContain("hash-do-cliente", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(ambiente.Logs.Registros, r => r.Mensagem.Contains("hash-do-cliente", StringComparison.Ordinal));

        var padrao = await ambiente.GetAsync($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}");
        Assert.Equal(4, padrao.Corpo!["registros"]!.AsArray().Count);
    }

    [Fact]
    public async Task Sem_registro_guardado_vem_vazio()
    {
        var ct = TestContext.Current.CancellationToken;
        var banco = $"t{Guid.NewGuid():N}";
        await using var ambiente = new AmbienteDaApi(containers, Ligada(banco));
        await FluxoDoCartaoAsync(ambiente);
        using (var cliente = new HttpClient())
        using (var metricas = new MetricasDaColeta())
        {
            var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = clickhouse.Url, Usuario = "coletor", Senha = "coletor-local", Banco = banco };
            await new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, NullLogger<BaseDeTransacoesClickHouse>.Instance).CriarAsync(ct);
        }

        var resposta = await ambiente.GetAsync($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}");

        Assert.Equal(200, resposta.Status);
        Assert.Equal(FluxoId, resposta.Corpo!["fluxoId"]!.GetValue<string>());
        Assert.Null(resposta.Corpo!["coletadoEm"]);
        Assert.Null(resposta.Corpo!["correlationId"]);
        Assert.Equal(0, resposta.Corpo!["total"]!.GetValue<int>());
        Assert.Empty(resposta.Corpo!["registros"]!.AsArray());
    }

    [Fact]
    public async Task Fluxo_inexistente_responde_404()
    {
        await using var ambiente = new AmbienteDaApi(containers, Ligada($"t{Guid.NewGuid():N}"));

        var resposta = await ambiente.GetAsync($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}");

        Assert.Equal(404, resposta.Status);
        Assert.Equal("application/problem+json", resposta.Resposta.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(resposta.Corpo!["correlationId"]);
    }

    [Fact]
    public async Task Com_a_base_desligada_responde_503()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await FluxoDoCartaoAsync(ambiente);

        var resposta = await ambiente.GetAsync($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}");

        Assert.Equal(503, resposta.Status);
        Assert.Equal("application/problem+json", resposta.Resposta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("a base de transações está desligada neste ambiente", resposta.Corpo!["detail"]!.GetValue<string>());
    }

    [Fact]
    public async Task Com_o_clickhouse_fora_responde_503()
    {
        await using var ambiente = new AmbienteDaApi(containers, Ligada("inexistente", new Uri("http://127.0.0.1:1/")));
        await FluxoDoCartaoAsync(ambiente);

        var resposta = await ambiente.GetAsync($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}");

        Assert.Equal(503, resposta.Status);
        Assert.Equal("a base de transações não respondeu.", resposta.Corpo!["detail"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("&limite=0", "limite")]
    [InlineData("&limite=201", "limite")]
    [InlineData("&limite=abc", "limite")]
    [InlineData("&limite=-1", "limite")]
    public async Task Limite_fora_da_faixa_responde_400_com_o_campo(string consulta, string campo)
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await FluxoDoCartaoAsync(ambiente);

        var resposta = await ambiente.GetAsync($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}{consulta}");

        Assert.Equal(400, resposta.Status);
        Assert.Equal("application/problem+json", resposta.Resposta.Content.Headers.ContentType?.MediaType);
        Assert.Contains(resposta.Corpo!["errors"]!.AsArray(), e => e!["campo"]!.GetValue<string>() == campo);
        Assert.NotNull(resposta.Corpo!["correlationId"]);
    }

    [Fact]
    public async Task Sem_id_responde_400_e_sem_token_401()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        var semId = await ambiente.GetAsync("/api/v1/fluxos/registros");
        var vazio = await ambiente.GetAsync("/api/v1/fluxos/registros?id=%20&limite=0");
        using var semToken = ambiente.SemToken();
        var naoAutenticado = await semToken.GetAsync(new Uri($"/api/v1/fluxos/registros?id={Uri.EscapeDataString(FluxoId)}", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(400, semId.Status);
        Assert.Contains(semId.Corpo!["errors"]!.AsArray(), e => e!["campo"]!.GetValue<string>() == "id");
        Assert.Equal(400, vazio.Status);
        Assert.Equal(["id", "limite"], vazio.Corpo!["errors"]!.AsArray().Select(e => e!["campo"]!.GetValue<string>()));
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, naoAutenticado.StatusCode);
    }
}
