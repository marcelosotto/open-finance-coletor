using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.Catalogo.Dominio;

namespace OpenFinance.Coletor.Catalogo.Leitura;

/// <summary>Recurso embutido ausente ou com formato inválido.</summary>
internal sealed class RecursoInvalidoException : Exception
{
    public RecursoInvalidoException()
    {
    }

    public RecursoInvalidoException(string message)
        : base(message)
    {
    }

    public RecursoInvalidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Lê e escreve o catálogo compacto e a tabela oficial com <see cref="JsonDocument"/> e
/// <see cref="Utf8JsonWriter"/>, sem reflexão (research R3 e R6).
/// </summary>
internal static class LeitorDeRecursos
{
    private static readonly string[] Metodos = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    public static CatalogoCompacto LerCatalogo(string json)
    {
        using var documento = Abrir(json, "catalogo.json");
        var raiz = documento.RootElement;
        if (Inteiro(raiz, "formato", "catalogo.json") != 1)
        {
            throw new RecursoInvalidoException("catalogo.json: formato diferente de 1.");
        }

        var operacoes = Lista(raiz, "operacoes", "catalogo.json")
            .Select(o => new OperacaoCompacta(
                Texto(o, "api", "catalogo.json"),
                Texto(o, "versao", "catalogo.json"),
                Texto(o, "versaoNaUrl", "catalogo.json"),
                Texto(o, "metodo", "catalogo.json"),
                Texto(o, "prefixo", "catalogo.json"),
                Texto(o, "caminho", "catalogo.json")))
            .ToList();
        return new CatalogoCompacto(Texto(raiz, "repositorio", "catalogo.json"), Texto(raiz, "commit", "catalogo.json"), operacoes);
    }

    public static TabelaDeEndpoints LerTabela(string json)
    {
        const string Nome = "tabela-de-endpoints.json";
        using var documento = Abrir(json, Nome);
        var raiz = documento.RootElement;
        var endpoints = Lista(raiz, "endpoints", Nome).Select(e => LerClasse(e, Nome)).ToList();
        var excluidas = Lista(raiz, "excluidas", Nome)
            .Select(e => new Exclusao(
                new ChaveDaOperacao(Texto(e, "contrato", Nome), Texto(e, "metodo", Nome), Texto(e, "caminho", Nome)),
                Texto(e, "motivo", Nome)))
            .ToList();
        return new TabelaDeEndpoints(
            Texto(raiz, "fonte", Nome), Inteiro(raiz, "timeoutSegundos", Nome), Inteiro(raiz, "tps", Nome), endpoints, excluidas);
    }

    /// <summary>
    /// Escreve o catálogo compacto ordenado por API, caminho e método, em UTF-8 sem BOM e com
    /// <c>\n</c>, para o diff ser estável.
    /// </summary>
    public static string EscreverCatalogo(CatalogoCompacto catalogo)
    {
        using var memoria = new MemoryStream();
        using (var escritor = new Utf8JsonWriter(memoria, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            escritor.WriteStartObject();
            escritor.WriteNumber("formato", 1);
            escritor.WriteString("repositorio", catalogo.Repositorio);
            escritor.WriteString("commit", catalogo.Commit);
            escritor.WriteStartArray("operacoes");
            foreach (var o in Ordenar(catalogo.Operacoes))
            {
                escritor.WriteStartObject();
                escritor.WriteString("api", o.Api);
                escritor.WriteString("versao", o.Versao);
                escritor.WriteString("versaoNaUrl", o.VersaoNaUrl);
                escritor.WriteString("metodo", o.Metodo);
                escritor.WriteString("prefixo", o.Prefixo);
                escritor.WriteString("caminho", o.Caminho);
                escritor.WriteEndObject();
            }

            escritor.WriteEndArray();
            escritor.WriteEndObject();
        }

        return Encoding.UTF8.GetString(memoria.ToArray()) + "\n";
    }

    public static IEnumerable<OperacaoCompacta> Ordenar(IEnumerable<OperacaoCompacta> operacoes) =>
        operacoes
            .OrderBy(o => o.Api, StringComparer.Ordinal)
            .ThenBy(o => o.Caminho, StringComparer.Ordinal)
            .ThenBy(o => o.Metodo, StringComparer.Ordinal);

    private static ClasseDoEndpoint LerClasse(JsonElement e, string nome)
    {
        var metodo = Texto(e, "metodo", nome);
        if (!Metodos.Contains(metodo, StringComparer.Ordinal))
        {
            throw new RecursoInvalidoException($"{nome}: método inválido '{metodo}'.");
        }

        return new ClasseDoEndpoint(
            Texto(e, "contrato", nome),
            Texto(e, "secao", nome),
            metodo,
            Texto(e, "caminho", nome),
            LerFrequencia(Texto(e, "frequencia", nome), nome),
            Inteiro(e, "slaMs", nome),
            LerTpm(e, nome),
            InteiroOuNulo(e, "limiteMensal", nome));
    }

    internal static ClasseDeFrequencia LerFrequencia(string valor, string nome) => valor switch
    {
        "alta" => ClasseDeFrequencia.Alta,
        "media-alta" => ClasseDeFrequencia.MediaAlta,
        "media" => ClasseDeFrequencia.Media,
        "baixa" => ClasseDeFrequencia.Baixa,
        _ => throw new RecursoInvalidoException($"{nome}: frequência inválida '{valor}'."),
    };

    internal static Tpm LerTpm(JsonElement e, string nome)
    {
        if (!e.TryGetProperty("tpm", out var tpm))
        {
            throw new RecursoInvalidoException($"{nome}: campo obrigatório ausente: tpm.");
        }

        return tpm.ValueKind switch
        {
            JsonValueKind.Null => new Tpm.NaoDefinido(),
            JsonValueKind.Number when tpm.TryGetInt32(out var valor) && valor > 0 => new Tpm.Fixo(valor),
            JsonValueKind.String when tpm.GetString() == "faixa-qca" => new Tpm.FaixaQca(),
            _ => throw new RecursoInvalidoException($"{nome}: tpm inválido '{tpm.GetRawText()}'."),
        };
    }

    private static JsonDocument Abrir(string json, string nome)
    {
        try
        {
            var documento = JsonDocument.Parse(json);
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                documento.Dispose();
                throw new RecursoInvalidoException($"{nome}: a raiz precisa ser um objeto.");
            }

            return documento;
        }
        catch (JsonException erro)
        {
            throw new RecursoInvalidoException($"{nome}: JSON inválido: {erro.Message}", erro);
        }
    }

    private static string Texto(JsonElement objeto, string campo, string nome) =>
        objeto.ValueKind == JsonValueKind.Object && objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()!
            : throw new RecursoInvalidoException($"{nome}: campo obrigatório ausente: {campo}.");

    private static int Inteiro(JsonElement objeto, string campo, string nome) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out var numero)
            ? numero
            : throw new RecursoInvalidoException($"{nome}: campo inteiro ausente: {campo}.");

    private static int? InteiroOuNulo(JsonElement objeto, string campo, string nome) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.Null ? null : Inteiro(objeto, campo, nome);

    private static IEnumerable<JsonElement> Lista(JsonElement objeto, string campo, string nome) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.Array
            ? [.. valor.EnumerateArray().Select(item => item.Clone())]
            : throw new RecursoInvalidoException($"{nome}: lista obrigatória ausente: {campo}.");
}
