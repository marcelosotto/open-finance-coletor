using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Catalogo;

public class CatalogoEmbutidoTests
{
    private static readonly ICatalogo Embutido = CatalogoEmbutido.Carregar();

    [Fact]
    public void O_catalogo_embutido_carrega_pronto_e_no_commit_do_travamento()
    {
        Assert.True(Embutido.Pronto, string.Join("; ", Embutido.Problemas));
        Assert.Equal("7bdb9c1a6c4c265d7aabcdbc662f94c61718135e", Embutido.Commit);
        Assert.Equal(TimeSpan.FromSeconds(15), Embutido.TimeoutComum);
        Assert.Equal(15, Embutido.Operacoes.Select(o => o.Api).Distinct().Count());
    }

    [Fact]
    public void Cada_linha_da_tabela_tem_uma_operacao_com_a_secao_como_familia()
    {
        var tabela = LeitorDeRecursos.LerTabela(File.ReadAllText(Repositorio.Caminho("config", "tabela-de-endpoints.json")));

        foreach (var linha in tabela.Endpoints)
        {
            var operacao = Embutido.Operacoes.SingleOrDefault(o => o.Api == linha.Contrato && o.Metodo == linha.Metodo && o.Caminho == linha.Caminho);
            Assert.True(operacao is not null, $"sem operação para {linha.Metodo} {linha.Contrato}{linha.Caminho}");
            Assert.Equal(linha.Secao, operacao.Familia);
            Assert.NotEmpty(operacao.Grupo);
            Assert.Equal(operacao.Prefixo + operacao.Caminho, operacao.Endpoint);
        }
    }

    [Theory]
    [InlineData(CatalogoEmbutido.RecursoDoCatalogo)]
    [InlineData(CatalogoEmbutido.RecursoDaTabela)]
    public void Recurso_ausente_deixa_o_catalogo_falho_sem_excecao(string ausente)
    {
        var catalogo = CatalogoEmbutido.Carregar(nome => nome == ausente ? null : CatalogoEmbutido.LerRecurso(nome));

        Assert.False(catalogo.Pronto);
        Assert.Contains($"recurso embutido ausente: {ausente}", catalogo.Problemas);
        Assert.Empty(catalogo.Operacoes);
        Assert.True(catalogo.Identificar("GET", "https://srv.exemplo/open-banking/accounts/v2/accounts").UnknownEndpoint);
    }

    [Fact]
    public void Recurso_invalido_deixa_o_catalogo_falho_sem_excecao()
    {
        var catalogo = CatalogoEmbutido.Carregar(nome => nome == CatalogoEmbutido.RecursoDoCatalogo ? "{ nada" : CatalogoEmbutido.LerRecurso(nome));

        Assert.False(catalogo.Pronto);
        Assert.Contains("catalogo.json: JSON inválido", Assert.Single(catalogo.Problemas), StringComparison.Ordinal);
    }

    [Fact]
    public void Recurso_inexistente_no_assembly_e_nulo()
    {
        Assert.Null(CatalogoEmbutido.LerRecurso("nao-existe.json"));
    }

    [Fact]
    public void Problemas_de_juncao_sao_listados()
    {
        var a = Fabrica.Op("accounts", "GET", "/accounts");
        var semLinha = Fabrica.Op("accounts", "GET", "/accounts/{id}");
        var tabela = Fabrica.Tabela(
            [
                Fabrica.Classe("accounts", "GET", "/accounts"),
                Fabrica.Classe("accounts", "GET", "/accounts"),
                Fabrica.Classe("accounts", "GET", "/sobra"),
                Fabrica.Classe("loans", "GET", "/contracts", secao: "Seção Nova"),
            ],
            [new Exclusao(new ChaveDaOperacao("x", "GET", "/y"), " ")]);

        var catalogo = CatalogoCarregado.Criar(
            new CatalogoCompacto("dono/specs", Fabrica.Commit, [a, a, semLinha, Fabrica.Op("loans", "GET", "/contracts")]),
            tabela);

        Assert.False(catalogo.Pronto);
        Assert.Equal(
            [
                "linha repetida na tabela oficial: GET accounts/accounts",
                "exclusão sem motivo: GET x/y",
                "operação repetida no catálogo: GET accounts/accounts",
                "operação sem linha na tabela oficial: GET accounts/accounts/{id}",
                "seção sem grupo: Seção Nova (GET loans/contracts)",
                "linha da tabela oficial sem operação: GET accounts/sobra",
            ],
            catalogo.Problemas);
    }

    [Fact]
    public void Operacao_excluida_com_motivo_nao_e_problema_e_fica_sem_classe()
    {
        var excluida = Fabrica.Op("payments", "POST", "/pix/payments");
        var catalogo = CatalogoCarregado.Criar(
            new CatalogoCompacto("dono/specs", Fabrica.Commit, [excluida]),
            Fabrica.Tabela([], [new Exclusao(excluida.Chave, "fora da primeira versão")]));

        Assert.True(catalogo.Pronto);
        var operacao = Assert.Single(catalogo.Operacoes);
        Assert.Null(catalogo.ClasseDe(operacao));
        var identificado = catalogo.Identificar("POST", "https://srv.exemplo/open-banking/payments/v2/pix/payments");
        Assert.False(identificado.UnknownEndpoint);
        Assert.Equal(string.Empty, identificado.FrequencyClass);
        Assert.Null(identificado.Classe);
    }
}
