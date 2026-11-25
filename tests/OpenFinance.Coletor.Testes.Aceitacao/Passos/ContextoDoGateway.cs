using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Pseudonimo.Dominio;
using OpenFinance.Coletor.Testes.Compartilhado;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>
/// Estado de um cenário do gateway (spec 003). O ambiente sobe na primeira chamada, depois de os passos
/// "Dado" ajustarem a configuração e os serviços. As medidas do processo vão para o contexto do envio, e os
/// passos de métrica da spec 002 valem para o gateway também.
/// </summary>
public sealed class ContextoDoGateway(ContextoDoEnvio envio) : IAsyncDisposable
{
    public static readonly Guid BancoEstavel = new("bbbbbbbb-2222-4222-8222-222222222222");
    public static readonly Guid BancoAlfa = new("dddddddd-4444-4444-8444-444444444444");

    private ActivityListener? _ouvinte;

    internal Dictionary<string, string?> Configuracao { get; } = [];

    internal List<Action<IServiceCollection>> Servicos { get; } = [];

    internal bool MqdFora { get; set; }

    internal AmbienteDoGateway? Ambiente { get; private set; }

    /// <summary>Uma chamada combinada nos passos "Dado", feita no passo "Quando".</summary>
    internal Func<Task>? ChamadaPendente { get; set; }

    /// <summary>Um registro montado à mão, para os cenários dos instantes e dos desfechos (RN06, RN06a).</summary>
    internal RegistroDeCaptura? RegistroDeDominio { get; set; }

    internal JsonElement? EventoDoDominio { get; set; }

    internal HttpResponseMessage? Resposta { get; set; }

    internal byte[] CorpoDaResposta { get; set; } = [];

    internal ConcurrentQueue<Activity> Atividades { get; } = new();

    public static Guid OrganizacaoDe(string nome) => nome switch
    {
        "Instituição A" => AmbienteDoGateway.Instituicao,
        "Banco Estável" => BancoEstavel,
        "Banco Alfa" => BancoAlfa,
        _ => throw new ArgumentException($"organização desconhecida no cenário: {nome}", nameof(nome)),
    };

    public static string ConsentimentoDe(string banco) => (banco.StartsWith("o ", StringComparison.Ordinal) ? banco[2..] : banco) switch
    {
        "Banco Estável" => AmbienteDoGateway.Mariana,
        "Banco Alfa" => AmbienteDoGateway.Aurora,
        _ => throw new ArgumentException($"banco sem consentimento de teste: {banco}", nameof(banco)),
    };

    internal Medidas Medidas() => envio.Medidas ?? throw new InvalidOperationException("o cenário não subiu o gateway.");

    internal async Task<AmbienteDoGateway> AmbienteAsync()
    {
        if (Ambiente is null)
        {
            var medidas = envio.Medidas ??= new Medidas();
            var fabrica = medidas.Fabrica;
            Ambiente = await AmbienteDoGateway.CriarAsync(
                servicos: s =>
                {
                    s.AddSingleton<IMeterFactory>(fabrica);
                    foreach (var ajuste in Servicos)
                    {
                        ajuste(s);
                    }
                },
                configuracao: Configuracao,
                mqdFora: MqdFora);
        }

        return Ambiente;
    }

    internal async Task<HttpResponseMessage> ChamarAsync(
        string consentId, string metodo, string rota, HttpContent? corpo = null, Action<HttpRequestMessage>? ajustar = null)
    {
        var ambiente = await AmbienteAsync();
        using var pedido = new HttpRequestMessage(new HttpMethod(metodo), AmbienteDoGateway.Url(consentId, rota)) { Content = corpo };
        ajustar?.Invoke(pedido);
        var resposta = await ambiente.Cliente.SendAsync(pedido);
        CorpoDaResposta = await resposta.Content.ReadAsByteArrayAsync();
        Resposta = resposta;
        return resposta;
    }

    internal async Task ExecutarPendenteAsync()
    {
        var pendente = ChamadaPendente ?? throw new InvalidOperationException("o cenário não combinou nenhuma chamada.");
        ChamadaPendente = null;
        await pendente();
    }

    internal async Task<IReadOnlyList<JsonElement>> EventosAsync(EstadoDoFalso falso, int quantidade) =>
        [.. (await (await AmbienteAsync()).EsperarAsync(falso, quantidade)).Select(e => e.Evento)];

    internal async Task<IReadOnlyList<JsonElement>> NoPcmAsync(int quantidade = 1) => await EventosAsync((await AmbienteAsync()).Pcm.Estado, quantidade);

    internal async Task<IReadOnlyList<JsonElement>> NoMqdAsync(int quantidade = 1) => await EventosAsync((await AmbienteAsync()).Mqd.Estado, quantidade);

    /// <summary>Troca o arquivo de consentimentos por estes, pseudonimizados pelo componente do processo.</summary>
    internal void UsarConsentimentos(string json) => Servicos.Add(s =>
    {
        s.RemoveAll<IRegistroDeConsentimentos>();
        s.AddSingleton<IRegistroDeConsentimentos>(sp => RegistroDeConsentimentosEmArquivo.DeConteudo(json, sp.GetRequiredService<Pseudonimizador>()));
    });

    internal static string Consentimento(string consentId, Guid banco, string documento, string contas = "") =>
        $$"""{"consentimentos":[{"consentId":"{{consentId}}","serverOrgId":"{{banco}}","endpointUriPrefix":"https://api.bancoestavel.exemplo","documento":"{{documento}}","contas":[{{contas}}]}]}""";

    /// <summary>Guarda os traces de todo o processo a partir deste ponto.</summary>
    internal void OuvirTraces()
    {
        _ouvinte ??= new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = Atividades.Enqueue,
        };
        ActivitySource.AddActivityListener(_ouvinte);
    }

    /// <summary>Todo texto que saiu do processo: eventos dos dois ingestores, logs e traces.</summary>
    internal IEnumerable<string> Saidas(bool comCorpoDoMqd = false)
    {
        var ambiente = Ambiente ?? throw new InvalidOperationException("o cenário não subiu o gateway.");
        foreach (var evento in ambiente.Pcm.Estado.Recebidos())
        {
            yield return evento.Evento.GetRawText();
        }

        foreach (var evento in ambiente.Mqd.Estado.Recebidos())
        {
            yield return comCorpoDoMqd || !evento.Evento.TryGetProperty("body", out _)
                ? evento.Evento.GetRawText()
                : JsonSerializer.Serialize(evento.Evento.EnumerateObject().Where(p => p.Name != "body").ToDictionary(p => p.Name, p => p.Value));
        }

        foreach (var registro in ambiente.Logs.Registros)
        {
            yield return registro.Mensagem;
        }

        foreach (var atividade in Atividades)
        {
            yield return atividade.DisplayName;
            foreach (var tag in atividade.TagObjects)
            {
                yield return $"{tag.Key}={tag.Value}";
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _ouvinte?.Dispose();
        Resposta?.Dispose();
        if (Ambiente is not null)
        {
            await Ambiente.DisposeAsync();
        }
    }
}

/// <summary>Ganchos dos cenários do gateway.</summary>
[Binding]
public sealed class GanchosDoGateway(ContextoDoGateway contexto)
{
    [AfterScenario(Order = 0)]
    public async Task Encerrar() => await contexto.DisposeAsync();
}
