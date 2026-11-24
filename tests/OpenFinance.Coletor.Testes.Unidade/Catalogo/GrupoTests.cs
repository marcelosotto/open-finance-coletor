using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Catalogo;

public class GrupoTests
{
    [Theory]
    [InlineData("Consentimento", "Consentimento")]
    [InlineData("Recursos", "Recursos")]
    [InlineData("Dados Cadastrais", "Dados Cadastrais")]
    [InlineData("Contas", "Contas")]
    [InlineData("Cartão de Crédito", "Cartão de Crédito")]
    [InlineData("Empréstimo", "Operações de Crédito")]
    [InlineData("Financiamento", "Operações de Crédito")]
    [InlineData("Adiantamento a Depositantes", "Operações de Crédito")]
    [InlineData("Direitos Creditórios Descontados", "Operações de Crédito")]
    [InlineData("Renda Fixa Bancária", "Investimentos")]
    [InlineData("Renda Fixa Crédito", "Investimentos")]
    [InlineData("Renda Variável", "Investimentos")]
    [InlineData("Tesouro Direto", "Investimentos")]
    [InlineData("Fundos", "Investimentos")]
    [InlineData("Câmbio", "Câmbio")]
    public void Cada_familia_tem_o_grupo_do_glossario(string familia, string grupo)
    {
        Assert.Equal(grupo, Grupos.De(familia));
    }

    [Fact]
    public void Familia_desconhecida_nao_tem_grupo()
    {
        Assert.Null(Grupos.De("Pagamentos"));
    }

    [Fact]
    public void Toda_secao_da_tabela_tem_grupo()
    {
        var tabela = LeitorDeRecursos.LerTabela(File.ReadAllText(Repositorio.Caminho("config", "tabela-de-endpoints.json")));

        Assert.Contains("F02", tabela.Fonte, StringComparison.Ordinal);
        Assert.Equal(300, tabela.Tps);
        foreach (var secao in tabela.Endpoints.Select(e => e.Secao).Distinct())
        {
            Assert.True(Grupos.De(secao) is not null, $"seção sem grupo: {secao}");
        }
    }
}
