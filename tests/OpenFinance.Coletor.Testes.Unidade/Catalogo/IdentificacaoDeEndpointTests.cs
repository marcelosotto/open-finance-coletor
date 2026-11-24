using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Catalogo;

public class IdentificacaoDeEndpointTests
{
    private static readonly ICatalogo Embutido = CatalogoEmbutido.Carregar();

    [Theory]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts/v2/accounts/abc-123/transactions?page=2", "/open-banking/accounts/v2/accounts/{accountId}/transactions", "Contas")]
    [InlineData("GET", "https://srv.exemplo/gw/x/open-banking/accounts/v2/accounts/", "/open-banking/accounts/v2/accounts", "Contas")]
    [InlineData("GET", "https://srv.exemplo/open-banking/credit-cards-accounts/v2/accounts", "/open-banking/credit-cards-accounts/v2/accounts", "Cartão de Crédito")]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts/v2/accounts/abc/transactions-current", "/open-banking/accounts/v2/accounts/{accountId}/transactions-current", "Contas")]
    [InlineData("get", "https://SRV.EXEMPLO:8443/open-banking/accounts/v2/accounts/abc#frag", "/open-banking/accounts/v2/accounts/{accountId}", "Contas")]
    [InlineData("GET", "/open-banking/accounts/v2/accounts", "/open-banking/accounts/v2/accounts", "Contas")]
    public void A_url_vira_o_template_oficial(string metodo, string url, string template, string familia)
    {
        var resultado = Embutido.Identificar(metodo, url);

        Assert.False(resultado.UnknownEndpoint);
        Assert.Equal(template, resultado.Endpoint);
        Assert.Equal("v2", resultado.ApiVersion);
        Assert.Equal(familia, resultado.Family);
        Assert.NotEmpty(resultado.Group);
        Assert.NotEmpty(resultado.FrequencyClass);
        Assert.NotNull(resultado.Classe);
    }

    [Fact]
    public void Contas_e_cartao_resolvem_cada_um_pela_sua_api()
    {
        var contas = Embutido.Identificar("GET", "https://srv.exemplo/open-banking/accounts/v2/accounts");
        var cartao = Embutido.Identificar("GET", "https://srv.exemplo/open-banking/credit-cards-accounts/v2/accounts");

        Assert.Equal(("accounts", "Contas"), (contas.Api, contas.Family));
        Assert.Equal(("credit-cards-accounts", "Cartão de Crédito"), (cartao.Api, cartao.Family));
    }

    [Fact]
    public void Contracts_resolve_pela_familia_de_credito_da_url()
    {
        var emprestimo = Embutido.Identificar("GET", "https://srv.exemplo/open-banking/loans/v2/contracts/c-1");
        var financiamento = Embutido.Identificar("GET", "https://srv.exemplo/open-banking/financings/v2/contracts/c-1");

        Assert.Equal(("loans", "Empréstimo", "Operações de Crédito"), (emprestimo.Api, emprestimo.Family, emprestimo.Group));
        Assert.Equal(("financings", "Financiamento", "Operações de Crédito"), (financiamento.Api, financiamento.Family, financiamento.Group));
    }

    [Theory]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts/v9/accounts", "v9")]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts/vx/accounts", "")]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts/2/accounts", "")]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts/x2/accounts", "")]
    [InlineData("GET", "https://srv.exemplo/qualquer/coisa", "")]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts/v2/accounts/a/b/c/d", "v2")]
    [InlineData("DELETE", "https://srv.exemplo/open-banking/accounts/v2/accounts", "v2")]
    [InlineData("GET", "https://srv.exemplo/open-banking/accounts", "")]
    [InlineData("GET", "https://srv.exemplo", "")]
    [InlineData("GET", "", "")]
    [InlineData("GET", null, "")]
    [InlineData("", "https://srv.exemplo/open-banking/accounts/v2/accounts", "")]
    [InlineData(null, "https://srv.exemplo/open-banking/accounts/v2/accounts", "")]
    public void Fora_do_catalogo_sai_desconhecido_sem_excecao(string? metodo, string? url, string versao)
    {
        var resultado = Embutido.Identificar(metodo, url);

        Assert.True(resultado.UnknownEndpoint);
        Assert.Equal(string.Empty, resultado.Endpoint);
        Assert.Equal(versao, resultado.ApiVersion);
        Assert.Equal(string.Empty, resultado.Family);
        Assert.Null(resultado.Classe);
    }

    [Fact]
    public void Segmento_codificado_e_decodificado_antes_da_comparacao()
    {
        var resultado = Embutido.Identificar("GET", "https://srv.exemplo/open-banking/accounts/v2/%61ccounts");

        Assert.Equal("/open-banking/accounts/v2/accounts", resultado.Endpoint);
    }

    [Fact]
    public void Excecao_interna_vira_desconhecido()
    {
        var catalogo = Fabrica.Catalogo((Fabrica.Op("accounts", "GET", "/accounts"), "Contas"));
        catalogo.Normalizador = _ => throw new InvalidOperationException("falha de teste");

        Assert.True(catalogo.Identificar("GET", "https://srv.exemplo/open-banking/accounts/v2/accounts").UnknownEndpoint);
    }

    [Theory]
    [InlineData(ClasseDeFrequencia.Alta, "alta")]
    [InlineData(ClasseDeFrequencia.MediaAlta, "media-alta")]
    [InlineData(ClasseDeFrequencia.Media, "media")]
    [InlineData(ClasseDeFrequencia.Baixa, "baixa")]
    public void A_classe_sai_com_o_nome_da_tabela(ClasseDeFrequencia frequencia, string nome)
    {
        Assert.Equal(nome, CatalogoCarregado.NomeDaFrequencia(frequencia));
    }

    [Fact]
    public void ClasseDe_exige_operacao()
    {
        Assert.Throws<ArgumentNullException>(() => Embutido.ClasseDe(null!));
    }

    [Fact]
    public void O_caminho_fixo_vence_o_parametro()
    {
        var catalogo = Fabrica.Catalogo(
            (Fabrica.Op("accounts", "GET", "/x/{id}"), "Contas"),
            (Fabrica.Op("accounts", "GET", "/x/transactions-current"), "Contas"),
            (Fabrica.Op("accounts", "GET", "/x/{id}/y"), "Contas"));

        Assert.Equal("/open-banking/accounts/v2/x/transactions-current", catalogo.Identificar("GET", "/open-banking/accounts/v2/x/transactions-current").Endpoint);
        Assert.Equal("/open-banking/accounts/v2/x/{id}", catalogo.Identificar("GET", "/open-banking/accounts/v2/x/abc").Endpoint);
        Assert.Equal("/open-banking/accounts/v2/x/{id}/y", catalogo.Identificar("GET", "/open-banking/accounts/v2/x/transactions-current/y").Endpoint);
    }
}
