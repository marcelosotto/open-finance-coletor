using System.Net;
using OpenFinance.Coletor.Captura.Gateway.Dominio;

namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>A requisição do sistema, já lida pelo host, para repassar ao proxy.</summary>
/// <param name="Metodo">O método HTTP.</param>
/// <param name="AlvoBruto">O caminho e a query depois do prefixo do gateway, como vieram: <c>/{consentId}/{rota}?{query}</c>.</param>
/// <param name="Cabecalhos">Todos os cabeçalhos da requisição; o repasse tira os de salto e o <c>Host</c>.</param>
/// <param name="Corpo">O corpo em streaming, ou nulo quando a requisição não tem corpo.</param>
public sealed record PedidoAoProxy(
    string Metodo,
    string AlvoBruto,
    IEnumerable<KeyValuePair<string, IEnumerable<string>>> Cabecalhos,
    Stream? Corpo);

/// <summary>O resultado do repasse até os cabeçalhos da resposta.</summary>
public sealed class RespostaDoProxy : IDisposable
{
    internal RespostaDoProxy(DesfechoDoRepasse desfecho, DateTimeOffset envio, DateTimeOffset fim, HttpResponseMessage? mensagem)
    {
        Desfecho = desfecho;
        Envio = envio;
        Fim = fim;
        Mensagem = mensagem;
    }

    public DesfechoDoRepasse Desfecho { get; }

    /// <summary>Antes do primeiro byte enviado ao proxy: o <c>timestamp</c> do evento.</summary>
    public DateTimeOffset Envio { get; }

    /// <summary>Quando os cabeçalhos chegaram (o primeiro byte), ou quando o repasse falhou.</summary>
    public DateTimeOffset Fim { get; }

    /// <summary>A resposta, só quando <see cref="Desfecho"/> é <see cref="DesfechoDoRepasse.Resposta"/>.</summary>
    public HttpResponseMessage? Mensagem { get; }

    public void Dispose() => Mensagem?.Dispose();
}

/// <summary>
/// Repassa a requisição ao proxy do fornecedor (research R2): <c>HttpClient</c> próprio, sem descompressão,
/// cookies nem redirecionamento, lendo só os cabeçalhos antes de voltar. O timeout usa o relógio injetado.
/// A desistência do sistema não cancela o repasse: o gateway lê o proxy até o fim (G6).
/// </summary>
public sealed class RepasseAoProxy : IDisposable
{
    private readonly HttpClient _cliente;
    private readonly string _base;
    private readonly TimeSpan _timeout;
    private readonly TimeProvider _relogio;

    public RepasseAoProxy(OpcoesDoGateway opcoes, TimeProvider relogio, HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        _base = (opcoes.Proxy.Url ?? throw new ArgumentException("Coletor:Gateway:Proxy:Url é obrigatória.", nameof(opcoes))).ToString().TrimEnd('/');
        _timeout = opcoes.TimeoutDoProxy;
        _relogio = relogio;
        _cliente = new HttpClient(handler ?? CriarHandler()) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>O handler do repasse: pool de conexões, sem descompressão, cookies, redirecionamento nem propagação de trace.</summary>
    public static SocketsHttpHandler CriarHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.None,
        UseCookies = false,
        AllowAutoRedirect = false,
        UseProxy = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),

        // O repasse não acrescenta cabeçalho: nem o traceparent do trace do processo.
        ActivityHeadersPropagator = null,
    };

    public async Task<RespostaDoProxy> EnviarAsync(PedidoAoProxy pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        using var mensagem = new HttpRequestMessage(new HttpMethod(pedido.Metodo), new Uri(_base + pedido.AlvoBruto, UriKind.Absolute));
        if (pedido.Corpo is not null)
        {
            mensagem.Content = new StreamContent(pedido.Corpo);
        }

        foreach (var (nome, valores) in pedido.Cabecalhos)
        {
            if (CabecalhosDeSalto.PassaAoProxy(nome) && !mensagem.Headers.TryAddWithoutValidation(nome, valores))
            {
                mensagem.Content?.Headers.TryAddWithoutValidation(nome, valores);
            }
        }

        using var limite = new CancellationTokenSource(_timeout, _relogio);
        var envio = _relogio.GetUtcNow();
        try
        {
            var resposta = await _cliente.SendAsync(mensagem, HttpCompletionOption.ResponseHeadersRead, limite.Token).ConfigureAwait(false);
            return new RespostaDoProxy(DesfechoDoRepasse.Resposta, envio, _relogio.GetUtcNow(), resposta);
        }
        catch (OperationCanceledException) when (limite.IsCancellationRequested)
        {
            return new RespostaDoProxy(DesfechoDoRepasse.Timeout, envio, _relogio.GetUtcNow(), null);
        }
        catch (HttpRequestException)
        {
            return new RespostaDoProxy(DesfechoDoRepasse.FalhaDeConexao, envio, _relogio.GetUtcNow(), null);
        }
    }

    public void Dispose() => _cliente.Dispose();
}
