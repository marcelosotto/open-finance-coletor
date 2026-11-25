using System.Globalization;
using System.Net.Http.Headers;
using OpenFinance.Coletor.Coleta.Execucao;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>
/// A chamada da coleta ao proxy do fornecedor, no formato <c>{proxy}/{consentId}/{rota}</c> (ADR-010). Lê a resposta
/// inteira, com teto, e transforma o timeout oficial de 15 s em <see cref="RespostaDoProxy.Timeout"/> (RN39). O token
/// vai só no cabeçalho, e nada aqui o loga.
/// </summary>
public sealed class ClienteDoProxy(HttpClient cliente, OpcoesDaColetaAtiva opcoes, TimeProvider relogio) : IClienteDoProxy
{
    public async Task<RespostaDoProxy> ChamarAsync(RequisicaoAoProxy requisicao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requisicao);
        var endereco = new Uri(opcoes.Proxy.Url!.ToString().TrimEnd('/') + "/" + Uri.EscapeDataString(requisicao.ConsentId) + requisicao.CaminhoEConsulta);
        using var pedido = new HttpRequestMessage(HttpMethod.Get, endereco);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", requisicao.Token);
        pedido.Headers.TryAddWithoutValidation("x-fapi-interaction-id", requisicao.FapiInteractionId.ToString("D"));
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(opcoes.Timeout);
        var envio = relogio.GetUtcNow();
        try
        {
            using var resposta = await cliente.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, limite.Token).ConfigureAwait(false);
            var (corpo, acima) = await LerAsync(resposta.Content, opcoes.TetoDaPagina, limite.Token).ConfigureAwait(false);
            return new RespostaDoProxy
            {
                Envio = envio,
                Fim = relogio.GetUtcNow(),
                Status = (int)resposta.StatusCode,
                FapiRecebido = resposta.Headers.TryGetValues("x-fapi-interaction-id", out var fapi) ? fapi.FirstOrDefault() : null,
                Corpo = corpo,
                CorpoAcimaDoTeto = acima,
                RetryAfter = RetryAfter(resposta.Headers.RetryAfter, envio),
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new RespostaDoProxy { Envio = envio, Fim = relogio.GetUtcNow(), Timeout = true };
        }
        catch (HttpRequestException)
        {
            return new RespostaDoProxy { Envio = envio, Fim = relogio.GetUtcNow() };
        }
    }

    internal static TimeSpan? RetryAfter(RetryConditionHeaderValue? cabecalho, DateTimeOffset agora) => cabecalho switch
    {
        { Delta: { } delta } => delta,
        { Date: { } data } => data > agora ? data - agora : TimeSpan.Zero,
        _ => null,
    };

    private static async Task<(ReadOnlyMemory<byte> Corpo, bool Acima)> LerAsync(HttpContent conteudo, long teto, CancellationToken cancellationToken)
    {
        var fluxo = await conteudo.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (fluxo.ConfigureAwait(false))
        {
            using var memoria = new MemoryStream();
            var buffer = new byte[81920];
            int lidos;
            while ((lidos = await fluxo.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (memoria.Length + lidos > teto)
                {
                    return (ReadOnlyMemory<byte>.Empty, true);
                }

                await memoria.WriteAsync(buffer.AsMemory(0, lidos), cancellationToken).ConfigureAwait(false);
            }

            return (memoria.ToArray(), false);
        }
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"ClienteDoProxy {{ Proxy = {opcoes.Proxy.Url} }}");
}
