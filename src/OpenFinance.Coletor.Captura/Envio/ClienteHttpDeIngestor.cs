using System.IO.Compression;
using System.Net.Http.Headers;
using OpenFinance.Coletor.Captura.Envio.Dominio;
using OpenFinance.Coletor.Contrato.Serializacao;

namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>Envia um lote a um ingestor.</summary>
public interface IClienteDeIngestor
{
    /// <summary>Nunca lança exceção por falha do ingestor: falha de rede e timeout voltam como <see cref="RespostaHttp.FalhaDeRede"/>.</summary>
    Task<RespostaHttp> EnviarAsync(Destino destino, string eventType, IReadOnlyList<EventoNoBuffer> lote, CancellationToken cancellationToken);
}

/// <summary>
/// <c>POST {url}/ingestao/v1/{eventType}</c> com o array JSON comprimido com gzip (contrato de envio).
/// <c>Authorization</c> só quando o destino tem credencial (research R10). Os cabeçalhos não vão para log.
/// </summary>
public sealed class ClienteHttpDeIngestor : IClienteDeIngestor, IDisposable
{
    private readonly OpcoesDoEnvio _opcoes;
    private readonly TimeProvider _relogio;
    private readonly Dictionary<Destino, HttpClient> _clientes;

    public ClienteHttpDeIngestor(OpcoesDoEnvio opcoes, TimeProvider relogio, Func<Destino, HttpMessageHandler>? manipulador = null)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        _opcoes = opcoes;
        _relogio = relogio ?? TimeProvider.System;
        _clientes = Enum.GetValues<Destino>().ToDictionary(
            d => d,
            d => new HttpClient(manipulador?.Invoke(d) ?? new SocketsHttpHandler(), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan });
    }

    public async Task<RespostaHttp> EnviarAsync(Destino destino, string eventType, IReadOnlyList<EventoNoBuffer> lote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lote);
        var opcoesDoDestino = _opcoes.Destinos.De(destino);
        if (string.IsNullOrEmpty(opcoesDoDestino.Url))
        {
            return RespostaHttp.FalhaDeRede;
        }

        using var limite = new CancellationTokenSource(_opcoes.Repeticao.TimeoutDaRequisicao, _relogio);
        using var ligado = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limite.Token);
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(opcoesDoDestino.Url.TrimEnd('/') + "/"), $"ingestao/v1/{eventType}"))
        {
            Content = Comprimir(lote),
        };
        if (!string.IsNullOrEmpty(opcoesDoDestino.Credencial))
        {
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opcoesDoDestino.Credencial);
        }

        try
        {
            using var resposta = await _clientes[destino].SendAsync(pedido, ligado.Token).ConfigureAwait(false);
            var corpo = await resposta.Content.ReadAsByteArrayAsync(ligado.Token).ConfigureAwait(false);
            var retryAfter = PoliticaDeRepeticao.LerRetryAfter(resposta.Headers.RetryAfter?.Delta, resposta.Headers.RetryAfter?.Date, _relogio.GetUtcNow());
            return new RespostaHttp((int)resposta.StatusCode, retryAfter, SerializadorDeEventos.LerResposta(corpo));
        }
        catch (HttpRequestException)
        {
            return RespostaHttp.FalhaDeRede;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return RespostaHttp.FalhaDeRede;
        }
    }

    public void Dispose()
    {
        foreach (var cliente in _clientes.Values)
        {
            cliente.Dispose();
        }
    }

    /// <summary>O array JSON dos eventos, já serializados, comprimido com gzip.</summary>
    internal static ByteArrayContent Comprimir(IReadOnlyList<EventoNoBuffer> lote)
    {
        using var memoria = new MemoryStream();
        using (var gzip = new GZipStream(memoria, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.WriteByte((byte)'[');
            for (var i = 0; i < lote.Count; i++)
            {
                if (i > 0)
                {
                    gzip.WriteByte((byte)',');
                }

                gzip.Write(lote[i].Json.Span);
            }

            gzip.WriteByte((byte)']');
        }

        var conteudo = new ByteArrayContent(memoria.ToArray());
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        conteudo.Headers.ContentEncoding.Add("gzip");
        return conteudo;
    }
}
