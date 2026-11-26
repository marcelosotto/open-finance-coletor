using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Captura.Gateway;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Host.Coleta;
using OpenFinance.Coletor.Host.Gateway;
using OpenFinance.Coletor.Host.Operacao;
using OpenFinance.Coletor.Host.Saude;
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

    /// <summary>
    /// Papéis deste processo: <c>coleta</c>, <c>operacao</c> e <c>gateway</c> (research R9 da spec 001, R1 da spec 003).
    /// Vazio liga todos; o gateway, só com <c>Coletor:Gateway:Proxy:Url</c> configurado.
    /// </summary>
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
    private static readonly string[] PapeisValidos = ["coleta", "operacao", "gateway"];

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
            .Select(p => $"Coletor:Papeis tem um papel desconhecido: {p}. Use coleta, operacao ou gateway."));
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
        var papeis = builder.Configuration.GetSection(ColetorOptions.Secao).Get<ColetorOptions>() ?? new ColetorOptions();
        var gateway = ComposicaoDoGateway.Adicionar(builder, papeis);
        var coleta = ComposicaoDaColeta.Adicionar(builder, papeis);
        AdicionarEnvio(builder, papeis, gateway);
        ComposicaoDaSaude.Adicionar(builder, coleta, gateway, papeis.TemPapel("operacao"));
        ComposicaoDaOperacao.AdicionarSecoes(builder);
        // A API de operação (spec 008): listada em Coletor:Papeis exige o token; com a lista vazia, só sobe com o token.
        var operacao = papeis.Papeis.Contains("operacao", StringComparer.OrdinalIgnoreCase)
            || (papeis.Papeis.Count == 0 && !string.IsNullOrWhiteSpace(builder.Configuration["Coletor:Operacao:Token"]));
        if (operacao)
        {
            ComposicaoDaOperacao.AdicionarApi(builder);
        }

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
            .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddMeter(MetricasDoEnvio.NomeDoMedidor, MetricasDoGateway.NomeDoMedidor, MetricasDaColeta.NomeDoMedidor));
        if (otlp)
        {
            telemetria.WithTracing(t => t.AddOtlpExporter()).WithMetrics(m => m.AddOtlpExporter());
        }

        var app = builder.Build();
        app.UseExceptionHandler();
        if (operacao)
        {
            ComposicaoDaOperacao.MapearApi(app);
        }

        app.MapearSaude();
        if (gateway)
        {
            app.MapearGateway(app.Services.GetRequiredService<OpcoesDoGateway>());
        }

        return app;
    }

    /// <summary>
    /// O envio aos ingestores (spec 002). No papel <c>coleta</c>, com o buffer durável no MongoDB
    /// (ADR-005); só no papel <c>gateway</c>, com o buffer em memória. Os dois destinos entram na
    /// prontidão (FR-025).
    /// </summary>
    private static void AdicionarEnvio(WebApplicationBuilder builder, ColetorOptions papeis, bool gateway)
    {
        var coleta = papeis.TemPapel("coleta");
        if (!coleta && !gateway)
        {
            return;
        }

        var envio = builder.Configuration.GetSection(OpcoesDoEnvio.Secao).Get<OpcoesDoEnvio>() ?? new OpcoesDoEnvio();
        var duravel = builder.Configuration.GetSection("Coletor:Mongo").Get<OpcoesDoBufferDuravel>() ?? new OpcoesDoBufferDuravel();
        var servicos = builder.Services;
        servicos.AdicionarEnvioDeEventos(envio);
        if (coleta)
        {
            servicos.AddSingleton(duravel);
            servicos.UsarBufferDeEnvio<BufferDuravelMongo>();
            servicos.AddSingleton<IRegistroDeAceites, RegistroDeAceites>();
            servicos.AddSingleton<IAvisosDeDesistencia, AvisosDeDesistencia>();
        }
        foreach (var destino in Enum.GetValues<Destino>())
        {
            servicos.AddSingleton<IVerificacaoDeProntidao>(sp => new VerificacaoDoDestino(destino, sp.GetRequiredService<IEstadoDoEnvio>()));
        }
    }

    private static ColetorOptions Opcoes(IServiceProvider servicos) =>
        servicos.GetRequiredService<IOptions<ColetorOptions>>().Value;
}
