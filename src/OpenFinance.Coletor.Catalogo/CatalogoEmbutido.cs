using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Leitura;

namespace OpenFinance.Coletor.Catalogo;

/// <summary>
/// O catálogo que vai dentro do pacote: lê os recursos embutidos, sem rede (FR-003, G8).
/// </summary>
public static class CatalogoEmbutido
{
    internal const string RecursoDoCatalogo = "catalogo.json";
    internal const string RecursoDaTabela = "tabela-de-endpoints.json";

    /// <summary>Carrega o catálogo. Nunca lança exceção: um problema deixa o catálogo não pronto.</summary>
    public static ICatalogo Carregar() => Carregar(LerRecurso);

    /// <summary>Carrega a partir de um leitor de recursos. Os testes usam para provar a garantia G8.</summary>
    internal static ICatalogo Carregar(Func<string, string?> lerRecurso)
    {
        try
        {
            var catalogo = lerRecurso(RecursoDoCatalogo);
            var tabela = lerRecurso(RecursoDaTabela);
            if (catalogo is null || tabela is null)
            {
                return CatalogoCarregado.Falho([$"recurso embutido ausente: {(catalogo is null ? RecursoDoCatalogo : RecursoDaTabela)}"]);
            }

            return CatalogoCarregado.Criar(LeitorDeRecursos.LerCatalogo(catalogo), LeitorDeRecursos.LerTabela(tabela));
        }
        catch (RecursoInvalidoException erro)
        {
            return CatalogoCarregado.Falho([erro.Message]);
        }
    }

    internal static string? LerRecurso(string nome)
    {
        using var stream = typeof(CatalogoEmbutido).Assembly.GetManifestResourceStream(nome);
        if (stream is null)
        {
            return null;
        }

        using var leitor = new StreamReader(stream);
        return leitor.ReadToEnd();
    }
}
