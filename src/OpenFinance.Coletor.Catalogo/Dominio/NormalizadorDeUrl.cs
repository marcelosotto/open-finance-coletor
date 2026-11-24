namespace OpenFinance.Coletor.Catalogo.Dominio;

/// <summary>Caminho de uma URL depois de <c>/open-banking/</c>, já separado em segmentos.</summary>
/// <param name="Segmentos">API no caminho, versão e o resto do caminho, decodificados.</param>
internal sealed record CaminhoNormalizado(IReadOnlyList<string> Segmentos)
{
    public string Prefixo => $"/open-banking/{Segmentos[0]}/{Segmentos[1]}";

    public string VersaoNaUrl => Segmentos[1];
}

/// <summary>
/// Normaliza a URL de uma chamada para a identificação (research R5): ignora esquema, host, porta,
/// query string, fragmento, barra final e o prefixo do servidor antes de <c>/open-banking/</c>.
/// </summary>
internal static class NormalizadorDeUrl
{
    private const string Marca = "/open-banking/";

    /// <summary>O caminho normalizado, ou nulo se a URL não tem <c>/open-banking/{api}/{versão}</c>.</summary>
    public static CaminhoNormalizado? Normalizar(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var caminho = url.AsSpan().Trim();
        var fim = caminho.IndexOfAny('?', '#');
        if (fim >= 0)
        {
            caminho = caminho[..fim];
        }

        var esquema = caminho.IndexOf("://", StringComparison.Ordinal);
        if (esquema >= 0)
        {
            var resto = caminho[(esquema + 3)..];
            var barra = resto.IndexOf('/');
            caminho = barra < 0 ? [] : resto[barra..];
        }

        var inicio = caminho.IndexOf(Marca, StringComparison.Ordinal);
        if (inicio < 0)
        {
            return null;
        }

        var depois = caminho[(inicio + Marca.Length)..];
        var segmentos = new List<string>();
        foreach (var faixa in depois.Split('/'))
        {
            var segmento = depois[faixa];
            if (!segmento.IsEmpty)
            {
                segmentos.Add(Decodificar(segmento.ToString()));
            }
        }

        return segmentos.Count < 2 ? null : new CaminhoNormalizado(segmentos);
    }

    private static string Decodificar(string segmento) =>
        segmento.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(segmento) : segmento;
}
