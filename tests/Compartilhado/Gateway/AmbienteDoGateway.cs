using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.ProxyFalso;
namespace OpenFinance.Coletor.Testes.Compartilhado;

/// <summary>
/// O Host só no papel <c>gateway</c>, com o proxy falso e os dois ingestores falsos em processo. Com
/// <c>relogioFalso</c>, o tempo do processo só anda quando o teste manda.
/// </summary>
internal sealed class AmbienteDoGateway : IAsyncDisposable
{
    public const string Mariana = "c-mariana-estavel";
    public const string Aurora = "c-aurora-alfa";
    public const string ChaveFalsa = "Y29sZXRvci1jaGF2ZS1mYWxzYS1kby1hbWJpZW50ZS1sb2NhbA==";
    public const string OutraChaveFalsa = "b3V0cmEtY2hhdmUtZmFsc2EtZG8tYW1iaWVudGUtbG9jYWw=";
    public static readonly Guid Instituicao = Exemplos.InstituicaoA;
    public static readonly Guid Software = Exemplos.SoftwareDaInstituicaoA;

    private AmbienteDoGateway(ProxyEmExecucao proxy, IngestorEmExecucao mqd, IngestorEmExecucao pcm, WebApplicationFactory<Program> fabrica, FakeTimeProvider? relogio, RegistroDeLogs logs)
    {
        Proxy = proxy;
        Mqd = mqd;
        Pcm = pcm;
        Fabrica = fabrica;
        Relogio = relogio;
        Logs = logs;
        Cliente = fabrica.CreateClient();
    }

    public ProxyEmExecucao Proxy { get; }

    public IngestorEmExecucao Mqd { get; }

    public IngestorEmExecucao Pcm { get; }

    public WebApplicationFactory<Program> Fabrica { get; }

    public FakeTimeProvider? Relogio { get; }

    public RegistroDeLogs Logs { get; }

    public HttpClient Cliente { get; }

    public IServiceProvider Servicos => Fabrica.Services;

    public IConfigurationRoot Configuracao => (IConfigurationRoot)Fabrica.Services.GetRequiredService<IConfiguration>();

    /// <summary>Muda a configuração em memória e avisa quem acompanha as mudanças, como um arquivo relido.</summary>
    public void Reconfigurar(IReadOnlyDictionary<string, string?> valores)
    {
        foreach (var (chave, valor) in valores)
        {
            Configuracao[chave] = valor;
        }

        Configuracao.Reload();
    }

    public static async Task<AmbienteDoGateway> CriarAsync(
        bool relogioFalso = false,
        Action<IServiceCollection>? servicos = null,
        IReadOnlyDictionary<string, string?>? configuracao = null,
        bool mqdFora = false)
    {
        var proxy = await ProxyFalsoApp.IniciarAsync(new OpcoesDoProxyFalso());
        var mqd = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd" });
        var pcm = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm" });
        var relogio = relogioFalso ? new FakeTimeProvider(DateTimeOffset.UtcNow) : null;
        var logs = new RegistroDeLogs();
        var valores = new Dictionary<string, string?>
        {
            ["Coletor:Papeis:0"] = "gateway",
            ["Coletor:Mongo:Conexao"] = "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=100",
            ["Coletor:Redis:Conexao"] = "127.0.0.1:1,connectTimeout=100",
            ["Coletor:Gateway:Proxy:Url"] = proxy.Endereco.ToString(),
            ["Coletor:Gateway:FonteDosConsentimentos"] = "arquivo",
            ["Coletor:Gateway:ContarConsumo"] = "false",
            ["Coletor:Gateway:ClientOrgId"] = Instituicao.ToString(),
            ["Coletor:Gateway:ClientSSId"] = Software.ToString(),
            ["Coletor:Pseudonimo:Versoes:0:Versao"] = "local-1",
            ["Coletor:Pseudonimo:Versoes:0:Estado"] = "ativa",
            ["Coletor:Pseudonimo:Versoes:0:Chave"] = ChaveFalsa,
            ["Coletor:Envio:Ambiente"] = Exemplos.Ambiente,
            ["Coletor:Envio:Lote:MaxEspera"] = "00:00:00.100",
            ["Coletor:Envio:Destinos:ValidadorMqd:Url"] = mqdFora ? "http://127.0.0.1:1" : mqd.Endereco.ToString(),
            ["Coletor:Envio:Destinos:ValidadorPcm:Url"] = pcm.Endereco.ToString(),
        };
        foreach (var (chave, valor) in configuracao ?? new Dictionary<string, string?>())
        {
            valores[chave] = valor;
        }

        var fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Testes");
            foreach (var (chave, valor) in valores)
            {
                web.UseSetting(chave, valor);
            }

            web.ConfigureLogging(l => l.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
            web.ConfigureTestServices(s =>
            {
                if (relogio is not null)
                {
                    s.AddSingleton<TimeProvider>(relogio);
                }

                servicos?.Invoke(s);
            });
        });
        return new AmbienteDoGateway(proxy, mqd, pcm, fabrica, relogio, logs);
    }

    /// <summary>Monta a URL do gateway: <c>/gateway/{consentId}{rota}</c>.</summary>
    public static Uri Url(string consentId, string rota) => new($"/gateway/{consentId}{rota}", UriKind.Relative);

    /// <summary>Espera os eventos chegarem a um ingestor falso. Com relógio falso, anda 1 s a cada volta.</summary>
    public async Task<IReadOnlyList<EventoRecebido>> EsperarAsync(EstadoDoFalso falso, int quantidade, TimeSpan? limite = null)
    {
        var ate = DateTime.UtcNow + (limite ?? TimeSpan.FromSeconds(20));
        while (true)
        {
            var recebidos = falso.Recebidos();
            if (recebidos.Count >= quantidade || DateTime.UtcNow > ate)
            {
                return recebidos;
            }

            Relogio?.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(50).ConfigureAwait(false);
        }
    }

    /// <summary>Espera até a condição valer, sem avançar o relógio.</summary>
    public static async Task<bool> EsperarAteAsync(Func<bool> condicao, TimeSpan? limite = null)
    {
        var ate = DateTime.UtcNow + (limite ?? TimeSpan.FromSeconds(20));
        while (!condicao())
        {
            if (DateTime.UtcNow > ate)
            {
                return false;
            }

            await Task.Delay(20).ConfigureAwait(false);
        }

        return true;
    }

    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await Fabrica.DisposeAsync().ConfigureAwait(false);
        await Proxy.DisposeAsync().ConfigureAwait(false);
        await Mqd.DisposeAsync().ConfigureAwait(false);
        await Pcm.DisposeAsync().ConfigureAwait(false);
    }
}
