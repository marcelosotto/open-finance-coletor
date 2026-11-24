using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Catalogo.Travamento;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>Spec que não serve para o catálogo: sem <c>servers</c>, prefixo fora do padrão ou operação repetida.</summary>
internal sealed class SpecInvalidaException : Exception
{
    public SpecInvalidaException()
    {
    }

    public SpecInvalidaException(string message)
        : base(message)
    {
    }

    public SpecInvalidaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// <c>catalogo gerar</c>: lê as specs travadas com Microsoft.OpenApi e escreve o catálogo compacto
/// que vai embutido na biblioteca (research R3).
/// </summary>
internal static partial class GerarCatalogo
{
    public const string SaidaPadrao = "src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json";

    private static readonly string[] Metodos = ["get", "put", "post", "delete", "patch"];

    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        var (_, catalogo) = Gerar(opcoes);
        var destino = opcoes.Valor("saida", SaidaPadrao);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destino))!);
        await File.WriteAllTextAsync(destino, LeitorDeRecursos.EscreverCatalogo(catalogo)).ConfigureAwait(false);
        await saida.WriteLineAsync($"{catalogo.Operacoes.Count} operações gravadas em {destino}.").ConfigureAwait(false);
        return 0;
    }

    /// <summary>Lê o travamento e as specs da pasta e monta o catálogo compacto.</summary>
    public static (TravaDasSpecs Trava, CatalogoCompacto Catalogo) Gerar(Opcoes opcoes)
    {
        var caminhoDaTrava = opcoes.Valor("lock", "specs.lock.json");
        var trava = TravaDasSpecs.Ler(caminhoDaTrava);
        var pasta = opcoes.Valor("pasta") ?? BaixarSpecs.PastaPadrao(caminhoDaTrava, trava.Commit);
        return (trava, Gerar(trava, pasta));
    }

    public static CatalogoCompacto Gerar(TravaDasSpecs trava, string pasta)
    {
        var operacoes = new List<OperacaoCompacta>();
        var chaves = new HashSet<ChaveDaOperacao>();
        foreach (var contrato in trava.Contratos)
        {
            var arquivo = Path.Combine(pasta, contrato.CaminhoLocal);
            if (!File.Exists(arquivo))
            {
                throw new SpecInvalidaException($"{contrato.CaminhoLocal}: arquivo não encontrado. Rode 'specs baixar'.");
            }

            foreach (var operacao in LerOperacoes(contrato.Id, contrato.CaminhoLocal, File.ReadAllText(arquivo)))
            {
                if (!chaves.Add(operacao.Chave))
                {
                    throw new SpecInvalidaException($"{contrato.CaminhoLocal}: operação repetida {operacao.Chave}.");
                }

                operacoes.Add(operacao);
            }
        }

        return new CatalogoCompacto(trava.Repositorio, trava.Commit, [.. LeitorDeRecursos.Ordenar(operacoes)]);
    }

    /// <summary>As operações de uma spec OpenAPI em YAML.</summary>
    public static IEnumerable<OperacaoCompacta> LerOperacoes(string api, string nomeDoArquivo, string yaml)
    {
        var documento = LerDocumento(yaml, nomeDoArquivo);
        var versao = documento["info"]?["version"]?.GetValue<string>() ?? string.Empty;
        var url = documento["servers"]?.AsArray().FirstOrDefault()?["url"]?.GetValue<string>()
            ?? throw new SpecInvalidaException($"{nomeDoArquivo}: spec sem servers[0].url.");
        var prefixo = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath.TrimEnd('/') : url.TrimEnd('/');
        if (PadraoDoPrefixo().Match(prefixo) is not { Success: true } casamento)
        {
            throw new SpecInvalidaException($"{nomeDoArquivo}: prefixo fora do padrão /open-banking/<api>/v<n>: '{prefixo}'.");
        }

        var versaoNaUrl = casamento.Groups[1].Value;
        var lista = new List<OperacaoCompacta>();
        foreach (var (caminho, item) in documento["paths"]?.AsObject() ?? [])
        {
            foreach (var metodo in Metodos.Where(m => item?[m] is JsonObject))
            {
                lista.Add(new OperacaoCompacta(api, versao, versaoNaUrl, metodo.ToUpperInvariant(), prefixo, caminho));
            }
        }

        return lista;
    }

    private static JsonObject LerDocumento(string yaml, string nomeDoArquivo)
    {
        var configuracao = new OpenApiReaderSettings();
        configuracao.AddYamlReader();
        var resultado = OpenApiDocument.Parse(yaml, "yaml", configuracao);
        var documento = resultado.Document
            ?? throw new SpecInvalidaException($"{nomeDoArquivo}: spec ilegível.");
        var json = documento.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0).GetAwaiter().GetResult();
        return JsonNode.Parse(json)!.AsObject();
    }

    [GeneratedRegex(@"^/open-banking/[a-z0-9-]+/(v\d+)$")]
    private static partial Regex PadraoDoPrefixo();
}

/// <summary><c>catalogo conferir</c>: o catálogo versionado é igual ao gerado das specs travadas.</summary>
internal static class ConferirCatalogo
{
    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        var (_, gerado) = GerarCatalogo.Gerar(opcoes);
        var destino = opcoes.Valor("saida", GerarCatalogo.SaidaPadrao);
        var esperado = LeitorDeRecursos.EscreverCatalogo(gerado);
        var atual = File.Exists(destino) ? (await File.ReadAllTextAsync(destino).ConfigureAwait(false)).Replace("\r\n", "\n", StringComparison.Ordinal) : string.Empty;
        if (string.Equals(atual, esperado, StringComparison.Ordinal))
        {
            await saida.WriteLineAsync($"Catálogo igual ao gerado ({gerado.Operacoes.Count} operações).").ConfigureAwait(false);
            return 0;
        }

        await saida.WriteLineAsync("FALHA Catálogo desatualizado: rode 'catalogo gerar'.").ConfigureAwait(false);
        var versionado = atual.Length == 0 ? new CatalogoCompacto(string.Empty, string.Empty, []) : LeitorDeRecursos.LerCatalogo(atual);
        var diferenca = ComparadorDeVersoes.Comparar(versionado, gerado);
        await saida.WriteLineAsync(diferenca.ParaMarkdown()).ConfigureAwait(false);
        return 1;
    }
}
