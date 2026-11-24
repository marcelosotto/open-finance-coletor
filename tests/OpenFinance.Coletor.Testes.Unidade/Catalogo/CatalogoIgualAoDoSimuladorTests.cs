using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Catalogo;

/// <summary>SC-001 e SC-005: mesmo travamento e mesma tabela do Simulator, e nenhuma rota à mão.</summary>
public class CatalogoIgualAoDoSimuladorTests
{
    private static string Normalizado(params string[] partes) =>
        File.ReadAllText(Repositorio.Caminho(partes)).Replace("\r\n", "\n", StringComparison.Ordinal);

    [Fact]
    public void O_travamento_e_igual_ao_do_simulator()
    {
        Assert.Equal(
            Normalizado("tests", "OpenFinance.Coletor.Testes.Unidade", "Catalogo", "dados", "simulador", "specs.lock.json"),
            Normalizado("specs.lock.json"));
    }

    [Fact]
    public void A_tabela_e_igual_a_do_simulator()
    {
        Assert.Equal(
            Normalizado("tests", "OpenFinance.Coletor.Testes.Unidade", "Catalogo", "dados", "simulador", "tabela-de-endpoints.json"),
            Normalizado("config", "tabela-de-endpoints.json"));
    }

    [Fact]
    public void O_catalogo_saiu_do_commit_travado_e_bate_com_a_tabela()
    {
        var catalogo = LeitorDeRecursos.LerCatalogo(Normalizado("src", "OpenFinance.Coletor.Catalogo", "Recursos", "catalogo.json"));
        var tabela = LeitorDeRecursos.LerTabela(Normalizado("config", "tabela-de-endpoints.json"));

        Assert.Contains($"\"commit\": \"{catalogo.Commit}\"", Normalizado("specs.lock.json"), StringComparison.Ordinal);
        var chavesDoCatalogo = catalogo.Operacoes.Select(o => o.Chave.ToString()).Order(StringComparer.Ordinal);
        var chavesDaTabela = tabela.Endpoints.Select(e => $"{e.Metodo} {e.Contrato}{e.Caminho}")
            .Concat(tabela.Excluidas.Select(e => e.Chave.ToString()))
            .Order(StringComparer.Ordinal);
        Assert.Equal(chavesDaTabela, chavesDoCatalogo);
    }
}
