using System.Text.Json;

namespace OpenFinance.Coletor.Captura.Gateway.Dominio;

/// <summary>Lê o código de erro do banco num corpo 4XX ou 5XX: <c>errors[0].code</c>. É pura.</summary>
public static class ErroDoBanco
{
    public static string? Codigo(ReadOnlySpan<byte> corpo)
    {
        if (corpo.IsEmpty)
        {
            return null;
        }

        try
        {
            var leitor = new Utf8JsonReader(corpo);
            using var documento = JsonDocument.ParseValue(ref leitor);
            var raiz = documento.RootElement;
            if (raiz.ValueKind == JsonValueKind.Object
                && raiz.TryGetProperty("errors", out var erros)
                && erros.ValueKind == JsonValueKind.Array
                && erros.GetArrayLength() > 0
                && erros[0].ValueKind == JsonValueKind.Object
                && erros[0].TryGetProperty("code", out var codigo)
                && codigo.ValueKind == JsonValueKind.String)
            {
                return codigo.GetString();
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
