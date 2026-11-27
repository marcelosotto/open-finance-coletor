using System.Text;

namespace OpenFinance.Coletor.Dominio.Configuracao;

/// <summary>O cursor não decodifica ou é de outra rota (FR-005).</summary>
public sealed class CursorInvalidoException : Exception
{
    public CursorInvalidoException()
        : base("o cursor é inválido para esta lista.")
    {
    }

    public CursorInvalidoException(string message)
        : base(message)
    {
    }

    public CursorInvalidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>O cursor opaco das listas: base64url de <c>{rota}|{chave}</c> (research R8).</summary>
public static class Cursor
{
    public static string Codificar(string rota, string chave)
    {
        ArgumentNullException.ThrowIfNull(rota);
        ArgumentNullException.ThrowIfNull(chave);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(rota + "|" + chave)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>A chave do cursor; nula sem cursor; <see cref="CursorInvalidoException"/> se não decodifica ou é de outra rota.</summary>
    public static string? Ler(string rota, string? cursor)
    {
        ArgumentNullException.ThrowIfNull(rota);
        if (string.IsNullOrEmpty(cursor))
        {
            return null;
        }

        string texto;
        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
            texto = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
        }
        catch (FormatException erro)
        {
            throw new CursorInvalidoException("o cursor é inválido para esta lista.", erro);
        }

        var prefixo = rota + "|";
        return texto.StartsWith(prefixo, StringComparison.Ordinal) && texto.Length > prefixo.Length
            ? texto[prefixo.Length..]
            : throw new CursorInvalidoException();
    }
}
