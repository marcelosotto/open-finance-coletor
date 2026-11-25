using OpenFinance.Coletor.Captura.Gateway.Dominio;

namespace OpenFinance.Coletor.Testes.Unidade.Gateway.Dominio;

/// <summary>T016: a leitura da URL do gateway (research R5).</summary>
public sealed class LeituraDaRotaTests
{
    [Theory]
    [InlineData("open-banking/accounts/v2/accounts", "/open-banking/accounts/v2/accounts")]
    [InlineData("/open-banking/consents/v3/consents/urn:x", "/open-banking/consents/v3/consents/urn:x")]
    [InlineData("token", "/token")]
    [InlineData("register", "/register")]
    public void Aceita_as_rotas_do_open_finance_e_as_de_token_e_cadastro(string rota, string esperado) =>
        Assert.Equal(esperado, LeituraDaRota.Validar("c-1", rota));

    [Theory]
    [InlineData(null, "open-banking/x")]
    [InlineData("", "open-banking/x")]
    [InlineData(" ", "open-banking/x")]
    [InlineData("c-1", null)]
    [InlineData("c-1", "")]
    [InlineData("c-1", "accounts/v2/accounts")]
    [InlineData("c-1", "open-bankingx/y")]
    [InlineData("c-1", "tokens")]
    [InlineData("c-1", "token/x")]
    public void Recusa_consentimento_vazio_rota_vazia_e_rota_fora_do_formato(string? consentId, string? rota) =>
        Assert.Null(LeituraDaRota.Validar(consentId, rota));

    [Theory]
    [InlineData("/open-banking/accounts/v2/accounts/{accountId}", "/open-banking/accounts/v2/accounts/acc-1", "acc-1")]
    [InlineData("/open-banking/accounts/v2/accounts/{accountId}/transactions", "/open-banking/accounts/v2/accounts/acc%201/transactions?page=2", "acc 1")]
    [InlineData("/open-banking/loans/v2/contracts/{contractId}/warranties", "/open-banking/loans/v2/contracts/k-9/warranties", "k-9")]
    [InlineData("/open-banking/consents/v3/consents/{consentId}", "/open-banking/consents/v3/consents/urn:c", null)]
    [InlineData("/open-banking/accounts/v2/accounts", "/open-banking/accounts/v2/accounts", null)]
    [InlineData("/open-banking/accounts/v2/accounts/{accountId}", "/open-banking/accounts/v2/accounts", null)]
    [InlineData(null, "/open-banking/accounts/v2/accounts", null)]
    [InlineData("/open-banking/accounts/v2/accounts/{accountId}", "", null)]
    public void Tira_o_recurso_do_template(string? template, string caminho, string? esperado) =>
        Assert.Equal(esperado, LeituraDaRota.Recurso(template, caminho));

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("?page=3", 3)]
    [InlineData("page-size=25&page=2", 2)]
    [InlineData("?page=0", 1)]
    [InlineData("?page=x", 1)]
    [InlineData("?pagina=4&page", 1)]
    public void Le_a_pagina_da_query(string? query, int esperado) => Assert.Equal(esperado, LeituraDaRota.Pagina(query));
}
