using System.Globalization;

namespace OpenFinance.Coletor.Dominio.Configuracao;

/// <summary>O <c>ETag</c> de uma seção ou transmissora: a versão entre aspas (research R5).</summary>
public static class EtagDaVersao
{
    public static string Formatar(long versao) => string.Create(CultureInfo.InvariantCulture, $"\"{versao}\"");

    /// <summary>A versão do <c>If-Match</c>; nulo quando mal formado (conta como versão diferente).</summary>
    public static long? Ler(string? ifMatch)
    {
        if (ifMatch is null)
        {
            return null;
        }

        var texto = ifMatch.Trim();
        if (texto.StartsWith("W/", StringComparison.Ordinal) || texto.Length < 3 || texto[0] != '"' || texto[^1] != '"')
        {
            return null;
        }

        return long.TryParse(texto.AsSpan(1, texto.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var versao) && versao > 0 ? versao : null;
    }
}
