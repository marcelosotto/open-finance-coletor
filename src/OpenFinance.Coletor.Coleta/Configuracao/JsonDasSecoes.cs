using System.Text.Json;
using System.Text.Json.Serialization;
using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>O JSON das seções: nomes em camelCase, todo campo obrigatório e nenhum campo desconhecido.</summary>
public static class JsonDasSecoes
{
    public static JsonSerializerOptions Opcoes { get; } = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
    };

    public static string Escrever<T>(T valor) => JsonSerializer.Serialize(valor, Opcoes);

    /// <summary>Lê o valor; <see cref="ValorInvalidoException"/> se o JSON não serve à seção.</summary>
    public static T Ler<T>(string json)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Opcoes) ?? throw new ValorInvalidoException("o valor não pode ser nulo.");
        }
        catch (JsonException erro)
        {
            var campo = string.IsNullOrEmpty(erro.Path) || erro.Path == "$" ? "valor" : erro.Path.TrimStart('$', '.');
            throw new ValorInvalidoException([new ErroDeCampo(campo, erro.Message)]);
        }
    }
}
