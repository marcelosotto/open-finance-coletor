using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using OpenFinance.Coletor.Contrato;

namespace OpenFinance.Coletor.IngestorFalso;

/// <summary>
/// Valida eventos contra os JSON Schema do contrato (research R3). Com a versão <c>0.4.0</c>, faz o
/// papel de um ingestor que não conhece os campos da 0.5.0: tira <c>accountHash</c> dos esquemas e
/// aceita qualquer <c>schemaVersion</c> 0.x.
/// </summary>
public sealed class ValidadorDeEsquema
{
    private readonly Dictionary<string, JsonSchema> _esquemas = new(StringComparer.Ordinal);

    public ValidadorDeEsquema(string versao = EsquemasDoContrato.Versao)
    {
        Versao = versao;
        var opcoes = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        foreach (var nome in EsquemasDoContrato.Nomes)
        {
            var texto = EsquemasDoContrato.Ler(nome);
            if (versao == "0.4.0")
            {
                texto = ParaVersaoAnterior(texto);
            }

            _esquemas[nome] = JsonSchema.FromText(texto, opcoes);
        }
    }

    public string Versao { get; }

    /// <summary>Nulo quando o evento passa; senão, o primeiro erro, com o caminho.</summary>
    public string? Validar(string nome, JsonElement evento)
    {
        if (!_esquemas.TryGetValue(nome, out var esquema))
        {
            return $"esquema desconhecido: {nome}";
        }

        var resultado = esquema.Evaluate(evento, new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (resultado.IsValid)
        {
            return null;
        }

        var erro = (resultado.Details ?? [])
            .Where(d => d.Errors is { Count: > 0 })
            .Select(d => $"{d.InstanceLocation}: {string.Join(", ", d.Errors!.Values)}")
            .FirstOrDefault();
        return erro ?? "o evento não passa no esquema";
    }

    private static string ParaVersaoAnterior(string texto)
    {
        var no = JsonNode.Parse(texto)!.AsObject();
        if (no["properties"] is JsonObject propriedades)
        {
            propriedades.Remove("accountHash");
            if (propriedades["schemaVersion"] is JsonObject versao)
            {
                versao["pattern"] = "^0\\.[0-9]+\\.[0-9]+$";
            }
        }

        if (no["$defs"]?["pseudonimos"]?["properties"] is JsonObject pseudonimos)
        {
            pseudonimos.Remove("accountHash");
        }

        return no.ToJsonString();
    }
}
