using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace OpenFinance.Coletor.Testes.Integracao.Saude;

/// <summary>US5 cenário 5, FR-017, FR-020.</summary>
public sealed class SaudeTests(ContainersFixture containers)
{
    [Fact]
    public async Task Vivo_responde_200()
    {
        await using var fabrica = Fabrica(containers.ConexaoDoRedis);
        using var cliente = fabrica.CreateClient();

        var resposta = await cliente.GetAsync(new Uri("/saude/vivo", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task Pronto_responde_200_com_mongo_redis_e_catalogo()
    {
        await using var fabrica = Fabrica(containers.ConexaoDoRedis);
        using var cliente = fabrica.CreateClient();

        var resposta = await cliente.GetAsync(new Uri("/saude/pronto", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var dependencias = corpo.RootElement.GetProperty("dependencias");
        Assert.Equal("pronto", dependencias.GetProperty("MongoDB").GetString());
        Assert.Equal("pronto", dependencias.GetProperty("Redis").GetString());
        Assert.Equal("pronto", dependencias.GetProperty("Catálogo").GetString());
    }

    [Fact]
    public async Task Sem_redis_pronto_da_503_em_problem_json_e_vivo_continua_200()
    {
        await using var fabrica = Fabrica("localhost:1,connectTimeout=200");
        using var cliente = fabrica.CreateClient();

        var pronto = await cliente.GetAsync(new Uri("/saude/pronto", UriKind.Relative), TestContext.Current.CancellationToken);
        var vivo = await cliente.GetAsync(new Uri("/saude/vivo", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, pronto.StatusCode);
        Assert.Equal("application/problem+json", pronto.Content.Headers.ContentType?.MediaType);
        using var corpo = JsonDocument.Parse(await pronto.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("fora", corpo.RootElement.GetProperty("dependencias").GetProperty("Redis").GetString());
        Assert.Contains("Redis", corpo.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, vivo.StatusCode);
    }

    [Fact]
    public async Task A_consulta_gera_trace_metrica_e_log()
    {
        var traces = new List<Activity>();
        var metricas = new List<Metric>();
        var logs = new List<LogRecord>();
        await using var fabrica = Fabrica(containers.ConexaoDoRedis, servicos =>
        {
            servicos.ConfigureOpenTelemetryTracerProvider(t => t.AddInMemoryExporter(traces));
            servicos.ConfigureOpenTelemetryMeterProvider(m => m.AddInMemoryExporter(metricas));
            servicos.ConfigureOpenTelemetryLoggerProvider(l => l.AddInMemoryExporter(logs));
        });
        using var cliente = fabrica.CreateClient();

        await cliente.GetAsync(new Uri("/saude/pronto", UriKind.Relative), TestContext.Current.CancellationToken);
        fabrica.Services.GetRequiredService<TracerProvider>().ForceFlush();
        fabrica.Services.GetRequiredService<MeterProvider>().ForceFlush();
        fabrica.Services.GetRequiredService<LoggerProvider>().ForceFlush();

        Assert.Contains(traces, a => a.DisplayName.Contains("/saude/pronto", StringComparison.Ordinal));
        Assert.Contains(metricas, m => m.Name == "http.server.request.duration");
        Assert.Contains(logs, l => l.FormattedMessage?.StartsWith("Prontidão consultada", StringComparison.Ordinal) == true);
    }

    private WebApplicationFactory<Program> Fabrica(string conexaoDoRedis, Action<IServiceCollection>? ajustar = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseSetting("Coletor:Mongo:Conexao", containers.ConexaoDoMongo);
            web.UseSetting("Coletor:Redis:Conexao", conexaoDoRedis);
            if (ajustar is not null)
            {
                web.ConfigureServices(ajustar);
            }
        });
}
