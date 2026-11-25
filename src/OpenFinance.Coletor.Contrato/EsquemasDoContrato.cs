using System.Reflection;

namespace OpenFinance.Coletor.Contrato;

/// <summary>Os JSON Schema publicados em <c>contratos/envio/{versão}/</c>, embutidos (research R3).</summary>
public static class EsquemasDoContrato
{
    public const string Versao = Eventos.VersaoDoContrato.Atual;

    /// <summary>Nomes dos esquemas, na ordem em que precisam ser carregados (o envelope primeiro).</summary>
    public static IReadOnlyList<string> Nomes { get; } =
        ["envelope", "chamada.capturada", "resposta.capturada", "paginacao.concluida", "resposta-do-ingestor"];

    /// <summary>Abre o esquema pelo nome, como <c>chamada.capturada</c>.</summary>
    public static Stream Abrir(string nome) =>
        typeof(EsquemasDoContrato).Assembly.GetManifestResourceStream($"Esquemas/{Versao}/{nome}.schema.json")
        ?? throw new ArgumentException($"esquema desconhecido: {nome}.", nameof(nome));

    /// <summary>O texto do esquema.</summary>
    public static string Ler(string nome)
    {
        using var leitor = new StreamReader(Abrir(nome));
        return leitor.ReadToEnd();
    }

    internal static Assembly Assembly => typeof(EsquemasDoContrato).Assembly;
}
