using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Infra.Envio;
using OpenFinance.Coletor.Infra.Saude;
using OpenFinance.Coletor.Operacao.Saude;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Host;

/// <summary>Configuração do Coletor (FR-021): endereços só por configuração, validados na subida.</summary>
public sealed class ColetorOptions
{
    public const string Secao = "Coletor";

    /// <summary>Papéis deste processo: <c>coleta</c>, <c>operacao</c> ou os dois (research R9). Vazio liga os dois.</summary>
    public IList<string> Papeis { get; init; } = [];

    [Required]
    public ConexaoOptions Mongo { get; init; } = new();

    [Required]
    public ConexaoOptions Redis { get; init; } = new();

    public bool TemPapel(string papel) => Papeis.Count == 0 || Papeis.Contains(papel, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Uma string de conexão.</summary>
public sealed class ConexaoOptions
{
    [Required(AllowEmptyStrings = false)]
    public string Conexao { get; init; } = string.Empty;
}

/// <summary>Valida as opções além das anotações.</summary>
internal sealed class ValidacaoDoColetor : IValidateOptions<ColetorOptions>
{
    private static readonly string[] PapeisValidos = ["coleta", "operacao"];

    public ValidateOptionsResult Validate(string? name, ColetorOptions options)
    {
        var falhas = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Mongo.Conexao))
        {
            falhas.Add("Coletor:Mongo:Conexao é obrigatório.");
        }

        if (string.IsNullOrWhiteSpace(options.Redis.Conexao))
        {
            falhas.Add("Coletor:Redis:Conexao é obrigatório.");
        }

        falhas.AddRange(options.Papeis
            .Where(p => !PapeisValidos.Contains(p, StringComparer.OrdinalIgnoreCase))
            .Select(p => $"Coletor:Papeis tem um papel desconhecido: {p}. Use coleta ou operacao."));
        return falhas.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(falhas);
    }
}

/// <summary>O catálogo carregou sem problema.</summary>
internal sealed class VerificacaoDoCatalogo(ICatalogo catalogo) : IVerificacaoDeProntidao
{
    public string Nome => "Catálogo";

    public Task<bool> VerificarAsync(CancellationToken cancellationToken) => Task.FromResult(catalogo.Pronto);
}

/// <summary>Monta o processo: opções, relógio, catálogo, clientes, OpenTelemetry e saúde.</summary>
public static class Composicao
{
    public const string NomeDoServico = "open-finance-coletor";

    public static WebApplication Montar(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var servicos = builder.Services;

        servicos.AddOptions<ColetorOptions>()
            .Bind(builder.Configuration.GetSection(ColetorOptions.Secao))
            .ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<ColetorOptions>, ValidacaoDoColetor>();

        servicos.AddSingleton(TimeProvider.System);
        servicos.AddSingleton(_ => CatalogoEmbutido.Carregar());
        servicos.AddSingleton<IMongoClient>(sp => new MongoClient(Opcoes(sp).Mongo.Conexao));
        servicos.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var configuracao = ConfigurationOptions.Parse(Opcoes(sp).Redis.Conexao);
            configuracao.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(configuracao);
        });

        servicos.AdicionarVerificacao<VerificacaoDoMongo>();
        servicos.AdicionarVerificacao<VerificacaoDoRedis>();
        servicos.AdicionarVerificacao<VerificacaoDoCatalogo>();
        servicos.AddProblemDetails();
        AdicionarEnvio(builder);

        var otlp = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        builder.Logging.AddOpenTelemetry(o =>
        {
            o.IncludeFormattedMessage = true;
            if (otlp)
            {
                o.AddOtlpExporter();
            }
        });
        var telemetria = servicos.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(NomeDoServico))
            .WithTracing(t => t.AddAspNetCoreInstrumentation())
            .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddMeter(MetricasDoEnvio.NomeDoMedidor));
        if (otlp)
        {
            telemetria.WithTracing(t => t.AddOtlpExporter()).WithMetrics(m => m.AddOtlpExporter());
        }

        var app = builder.Build();
        app.UseExceptionHandler();
        app.MapearSaude();
        return app;
    }

    /// <summary>
    /// O envio aos ingestores (spec 002). No papel <c>coleta</c>, com o buffer durável no MongoDB
    /// (ADR-005). Os dois destinos entram na prontidão (FR-025).
    /// </summary>
    private static void AdicionarEnvio(WebApplicationBuilder builder)
    {
        var papeis = builder.Configuration.GetSection(ColetorOptions.Secao).Get<ColetorOptions>() ?? new ColetorOptions();
        if (!papeis.TemPapel("coleta"))
        {
            return;
        }

        var envio = builder.Configuration.GetSection(OpcoesDoEnvio.Secao).Get<OpcoesDoEnvio>() ?? new OpcoesDoEnvio();
        var duravel = builder.Configuration.GetSection("Coletor:Mongo").Get<OpcoesDoBufferDuravel>() ?? new OpcoesDoBufferDuravel();
        var servicos = builder.Services;
        servicos.AddSingleton(duravel);
        servicos.AdicionarEnvioDeEventos(envio).UsarBufferDeEnvio<BufferDuravelMongo>();
        servicos.AddSingleton<IRegistroDeAceites, RegistroDeAceites>();
        servicos.AddSingleton<IAvisosDeDesistencia, AvisosDeDesistencia>();
        foreach (var destino in Enum.GetValues<Destino>())
        {
            servicos.AddSingleton<IVerificacaoDeProntidao>(sp => new VerificacaoDoDestino(destino, sp.GetRequiredService<IEstadoDoEnvio>()));
        }
    }

    private static ColetorOptions Opcoes(IServiceProvider servicos) =>
        servicos.GetRequiredService<IOptions<ColetorOptions>>().Value;
}
