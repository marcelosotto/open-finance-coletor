using System.Text;

namespace OpenFinance.Coletor.Pseudonimo.Dominio;

/// <summary>
/// Normalização antes do HMAC (ADR-006, RN76). Documento: só letras e dígitos, em maiúsculas; CPF com 11
/// dígitos ou CNPJ com 14 caracteres, inclusive o alfanumérico. Conta: <c>conta|{compe}|{agencia}|{numero}|{digito}</c>.
/// </summary>
public static class Normalizacao
{
    /// <summary>O documento normalizado, ou nulo quando ele não é um CPF nem um CNPJ.</summary>
    public static string? Documento(string? documento)
    {
        if (string.IsNullOrWhiteSpace(documento))
        {
            return null;
        }

        var texto = new StringBuilder(documento.Length);
        for (var i = 0; i < documento.Length; i++)
        {
            var c = documento[i];
            if (char.IsAsciiLetterOrDigit(c))
            {
                texto.Append(char.ToUpperInvariant(c));
            }
        }

        var normalizado = texto.ToString();
        if (normalizado.Length == 11)
        {
            return SoDigitos(normalizado) ? normalizado : null;
        }

        // CNPJ alfanumérico: 12 caracteres alfanuméricos e 2 dígitos verificadores.
        return normalizado.Length == 14 && SoDigitos(normalizado[12..]) ? normalizado : null;
    }

    /// <summary>A conta normalizada pela RN76, ou nula quando um campo é inválido.</summary>
    public static string? Conta(string? compeCode, string? branchCode, string? number, string? checkDigit)
    {
        var compe = compeCode?.Trim() ?? string.Empty;
        var agencia = branchCode?.Trim() ?? string.Empty;
        var numero = number?.Trim() ?? string.Empty;
        var digito = checkDigit?.Trim() ?? string.Empty;
        if (compe.Length is 0 or > 3 || !SoDigitos(compe)
            || agencia.Length > 4 || !SoDigitos(agencia)
            || numero.Length == 0 || !SoDigitos(numero)
            || digito.Length != 1 || !char.IsAsciiLetterOrDigit(digito[0]))
        {
            return null;
        }

        var semZeros = numero.TrimStart('0');
        return string.Join(
            '|',
            "conta",
            compe.PadLeft(3, '0'),
            agencia.Length == 0 ? string.Empty : agencia.PadLeft(4, '0'),
            semZeros.Length == 0 ? "0" : semZeros,
            char.ToUpperInvariant(digito[0]).ToString());
    }

    private static bool SoDigitos(string texto)
    {
        for (var i = 0; i < texto.Length; i++)
        {
            if (!char.IsAsciiDigit(texto[i]))
            {
                return false;
            }
        }

        return true;
    }
}
