using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Infra.Consentimentos;

/// <summary>
/// A lista paginada do contrato de consentimentos, por HTTP (research R9). Cada página é entregue ao chegar, sem
/// juntar a lista inteira em memória. O <c>links.next</c> é seguido como veio; um relativo vale a partir do endereço
/// da lista.
/// </summary>
public sealed class ListaHttp(HttpClient cliente, OpcoesDosConsentimentos opcoes) : IListaDeConsentimentos
{
    /// <summary>Um teto de páginas contra uma fonte que devolva o mesmo <c>next</c> para sempre.</summary>
    public const int MaximoDePaginas = 100_000;

    public async IAsyncEnumerable<IReadOnlyList<JsonElement>> LerAsync(
        DateTimeOffset? atualizadoDesde, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var lista = new Uri(opcoes.Lista.Url, UriKind.Absolute);
        Uri? endereco = PrimeiraPagina(lista, opcoes.Lista.Tamanho, atualizadoDesde);
        for (var pagina = 1; endereco is not null; pagina++)
        {
            if (pagina > MaximoDePaginas)
            {
                throw new FalhaDaListaException($"a lista passou de {MaximoDePaginas} páginas.");
            }

            var (itens, proxima) = await LerPaginaAsync(endereco, pagina, cancellationToken).ConfigureAwait(false);
            yield return itens;
            endereco = proxima is null ? null : new Uri(lista, proxima);
        }
    }

    internal static Uri PrimeiraPagina(Uri lista, int tamanho, DateTimeOffset? atualizadoDesde)
    {
        var consulta = string.Create(CultureInfo.InvariantCulture, $"pagina=1&tamanho={tamanho}");
        if (atualizadoDesde is { } desde)
        {
            consulta += "&atualizadoDesde=" + Uri.EscapeDataString(desde.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
        }

        var construtor = new UriBuilder(lista);
        construtor.Query = string.IsNullOrEmpty(construtor.Query) ? consulta : construtor.Query.TrimStart('?') + "&" + consulta;
        return construtor.Uri;
    }

    private async Task<(IReadOnlyList<JsonElement> Itens, string? Proxima)> LerPaginaAsync(Uri endereco, int pagina, CancellationToken cancellationToken)
    {
        try
        {
            using var resposta = await cliente.GetAsync(endereco, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (resposta.StatusCode != HttpStatusCode.OK)
            {
                throw new FalhaDaListaException($"a página {pagina} da lista respondeu {(int)resposta.StatusCode}.");
            }

            var corpo = await resposta.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (corpo.ConfigureAwait(false))
            {
                using var documento = await JsonDocument.ParseAsync(corpo, cancellationToken: cancellationToken).ConfigureAwait(false);
                return Ler(documento.RootElement, pagina);
            }
        }
        catch (HttpRequestException erro)
        {
            throw new FalhaDaListaException($"a página {pagina} da lista não respondeu ({erro.HttpRequestError}).", erro);
        }
        catch (JsonException erro)
        {
            throw new FalhaDaListaException($"a página {pagina} da lista não é JSON.", erro);
        }
        catch (TaskCanceledException erro) when (!cancellationToken.IsCancellationRequested)
        {
            throw new FalhaDaListaException($"a página {pagina} da lista passou do tempo.", erro);
        }
    }

    private static (IReadOnlyList<JsonElement>, string?) Ler(JsonElement raiz, int pagina)
    {
        if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("data", out var dados) || dados.ValueKind != JsonValueKind.Array)
        {
            throw new FalhaDaListaException($"a página {pagina} da lista está fora do contrato: falta data.");
        }

        var itens = new List<JsonElement>(dados.GetArrayLength());
        foreach (var item in dados.EnumerateArray())
        {
            itens.Add(item.Clone());
        }

        string? proxima = null;
        if (raiz.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Object
            && links.TryGetProperty("next", out var next) && next.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(next.GetString()))
        {
            proxima = next.GetString();
        }

        return (itens, proxima);
    }
}
