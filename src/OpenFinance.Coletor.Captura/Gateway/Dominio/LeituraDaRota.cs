namespace OpenFinance.Coletor.Captura.Gateway.Dominio;

/// <summary>
/// Lê a URL do gateway (research R5): <c>{prefixo}/{consentId}/{rota}</c>. A rota começa por
/// <c>open-banking/</c>, ou é <c>token</c> ou <c>register</c>.
/// </summary>
public static class LeituraDaRota
{
    /// <summary>A rota com a barra inicial, ou nula quando o consentimento ou a rota não servem.</summary>
    public static string? Validar(string? consentId, string? rota)
    {
        if (string.IsNullOrWhiteSpace(consentId) || string.IsNullOrWhiteSpace(rota))
        {
            return null;
        }

        var caminho = "/" + rota.TrimStart('/');
        return caminho.StartsWith("/open-banking/", StringComparison.Ordinal) || caminho is "/token" or "/register"
            ? caminho
            : null;
    }

    /// <summary>
    /// O identificador do recurso na rota: o valor do primeiro parâmetro do template que termina em
    /// <c>Id}</c> e não é de consentimento (como <c>{accountId}</c> ou <c>{contractId}</c>).
    /// </summary>
    public static string? Recurso(string? template, string caminho)
    {
        if (string.IsNullOrEmpty(template) || string.IsNullOrEmpty(caminho))
        {
            return null;
        }

        var partesDoTemplate = template.Split('/');
        var partesDoCaminho = caminho.Split('?')[0].Split('/');
        if (partesDoTemplate.Length != partesDoCaminho.Length)
        {
            return null;
        }

        for (var i = 0; i < partesDoTemplate.Length; i++)
        {
            var parte = partesDoTemplate[i];
            if (parte.StartsWith('{') && parte.EndsWith("Id}", StringComparison.Ordinal) && !parte.Equals("{consentId}", StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString(partesDoCaminho[i]);
            }
        }

        return null;
    }

    /// <summary>O número da página na query (<c>page</c>), ou 1.</summary>
    public static int Pagina(string? query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return 1;
        }

        var pares = query.TrimStart('?').Split('&');
        for (var i = 0; i < pares.Length; i++)
        {
            var par = pares[i].Split('=', 2);
            if (par.Length == 2 && par[0] == "page" && int.TryParse(par[1], System.Globalization.CultureInfo.InvariantCulture, out var pagina) && pagina >= 1)
            {
                return pagina;
            }
        }

        return 1;
    }
}
