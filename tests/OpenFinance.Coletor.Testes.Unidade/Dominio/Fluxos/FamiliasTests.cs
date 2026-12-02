using System.Text.Json;
using System.Text.Json.Nodes;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Fluxos;

/// <summary>
/// As famílias da coleta ativa contra os contratos oficiais fixados (RN11, RN12, RN13, RN14, RN17): o <c>type</c> da
/// API de Recursos 3.1.0, as permissões da API de Consentimentos 3.3.1, a rota, os filtros e a periodicidade.
/// </summary>
public class FamiliasTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);
    private static readonly ICatalogo Catalogo = CatalogoEmbutido.Carregar();

    /// <summary>O <c>type</c>, a família e as permissões de cada família, para o plano de um consentimento completo.</summary>
    private static readonly (string Tipo, string Familia, string Permissao, string Leitura)[] TodasAsFamilias =
    [
        ("ACCOUNT", "contas", "ACCOUNTS_TRANSACTIONS_READ", "ACCOUNTS_READ"),
        ("CREDIT_CARD_ACCOUNT", "cartao", "CREDIT_CARDS_ACCOUNTS_BILLS_READ", "CREDIT_CARDS_ACCOUNTS_READ"),
        ("LOAN", "emprestimo", "LOANS_PAYMENTS_READ", "LOANS_READ"),
        ("FINANCING", "financiamento", "FINANCINGS_PAYMENTS_READ", "FINANCINGS_READ"),
        ("UNARRANGED_ACCOUNT_OVERDRAFT", "adiantamento_a_depositantes", "UNARRANGED_ACCOUNTS_OVERDRAFT_PAYMENTS_READ", "UNARRANGED_ACCOUNTS_OVERDRAFT_READ"),
        ("INVOICE_FINANCING", "direitos_creditorios", "INVOICE_FINANCINGS_PAYMENTS_READ", "INVOICE_FINANCINGS_READ"),
        ("EXCHANGE", "cambio", "EXCHANGES_READ", "EXCHANGES_READ"),
        ("BANK_FIXED_INCOME", "renda_fixa_bancaria", "BANK_FIXED_INCOMES_READ", "BANK_FIXED_INCOMES_READ"),
        ("CREDIT_FIXED_INCOME", "renda_fixa_credito", "CREDIT_FIXED_INCOMES_READ", "CREDIT_FIXED_INCOMES_READ"),
        ("VARIABLE_INCOME", "renda_variavel", "VARIABLE_INCOMES_READ", "VARIABLE_INCOMES_READ"),
        ("TREASURE_TITLE", "tesouro_direto", "TREASURE_TITLES_READ", "TREASURE_TITLES_READ"),
        ("FUND", "fundos", "FUNDS_READ", "FUNDS_READ"),
    ];

    /// <summary>
    /// Uma linha por família: <c>type</c>, família, fluxo, permissão do fluxo, permissão de leitura da família, API,
    /// caminho, variante recente, filtro de data e periodicidade padrão.
    /// </summary>
    public static TheoryData<string, string, string, string, string, string, string, string?, string?, string> Linhas => new()
    {
        { "ACCOUNT", "contas", "transacoes", "ACCOUNTS_TRANSACTIONS_READ", "ACCOUNTS_READ", "accounts", "/accounts/{accountId}/transactions", "/accounts/{accountId}/transactions-current", "fromBookingDate", "P1D" },
        { "CREDIT_CARD_ACCOUNT", "cartao", "faturas", "CREDIT_CARDS_ACCOUNTS_BILLS_READ", "CREDIT_CARDS_ACCOUNTS_READ", "credit-cards-accounts", "/accounts/{creditCardAccountId}/bills", null, "fromDueDate", "P1M" },
        { "LOAN", "emprestimo", "pagamentos", "LOANS_PAYMENTS_READ", "LOANS_READ", "loans", "/contracts/{contractId}/payments", null, null, "P7D" },
        { "FINANCING", "financiamento", "pagamentos", "FINANCINGS_PAYMENTS_READ", "FINANCINGS_READ", "financings", "/contracts/{contractId}/payments", null, null, "P7D" },
        { "UNARRANGED_ACCOUNT_OVERDRAFT", "adiantamento_a_depositantes", "pagamentos", "UNARRANGED_ACCOUNTS_OVERDRAFT_PAYMENTS_READ", "UNARRANGED_ACCOUNTS_OVERDRAFT_READ", "unarranged-accounts-overdraft", "/contracts/{contractId}/payments", null, null, "P7D" },
        { "INVOICE_FINANCING", "direitos_creditorios", "pagamentos", "INVOICE_FINANCINGS_PAYMENTS_READ", "INVOICE_FINANCINGS_READ", "invoice-financings", "/contracts/{contractId}/payments", null, null, "P7D" },
        { "EXCHANGE", "cambio", "eventos", "EXCHANGES_READ", "EXCHANGES_READ", "exchanges", "/operations/{operationId}/events", null, null, "P7D" },
        { "BANK_FIXED_INCOME", "renda_fixa_bancaria", "transacoes", "BANK_FIXED_INCOMES_READ", "BANK_FIXED_INCOMES_READ", "bank-fixed-incomes", "/investments/{investmentId}/transactions", "/investments/{investmentId}/transactions-current", "fromTransactionDate", "P2D" },
        { "CREDIT_FIXED_INCOME", "renda_fixa_credito", "transacoes", "CREDIT_FIXED_INCOMES_READ", "CREDIT_FIXED_INCOMES_READ", "credit-fixed-incomes", "/investments/{investmentId}/transactions", "/investments/{investmentId}/transactions-current", "fromTransactionDate", "P2D" },
        { "VARIABLE_INCOME", "renda_variavel", "transacoes", "VARIABLE_INCOMES_READ", "VARIABLE_INCOMES_READ", "variable-incomes", "/investments/{investmentId}/transactions", "/investments/{investmentId}/transactions-current", "fromTransactionDate", "P6D" },
        { "TREASURE_TITLE", "tesouro_direto", "transacoes", "TREASURE_TITLES_READ", "TREASURE_TITLES_READ", "treasure-titles", "/investments/{investmentId}/transactions", "/investments/{investmentId}/transactions-current", "fromTransactionDate", "P2D" },
        { "FUND", "fundos", "transacoes", "FUNDS_READ", "FUNDS_READ", "funds", "/investments/{investmentId}/transactions", "/investments/{investmentId}/transactions-current", "fromTransactionConversionDate", "P2D" },
    };

    [Theory]
    [MemberData(nameof(Linhas))]
    public void Cada_familia_segue_o_contrato_oficial(
        string tipo, string familia, string fluxo, string permissao, string leitura, string api, string caminho, string? recente, string? filtroDe, string periodicidade)
    {
        Assert.Equal(familia, Familias.DoTipo(tipo));
        Assert.Contains(tipo, Familias.TiposDa(familia));
        Assert.True(Familias.Permitida(familia, [leitura]));
        Assert.False(Familias.Permitida(familia, [permissao == leitura ? "RESOURCES_READ" : permissao]));

        var daTabela = Familias.Fluxo(familia, fluxo)!;
        Assert.Equal(permissao, daTabela.Permissao);
        Assert.Equal(periodicidade, daTabela.PeriodicidadePadrao);

        var rota = RotasDaColeta.Para(familia, fluxo)!;
        Assert.Equal((api, caminho, recente, filtroDe), (rota.Api, rota.Caminho, rota.CaminhoRecente, rota.FiltroDe));
        Assert.Equal(filtroDe?.Replace("from", "to", StringComparison.Ordinal), rota.FiltroAte);
        Assert.Equal(rota.Parametro, caminho.Split('{', '}')[1]);
    }

    [Fact]
    public void Todo_type_da_api_de_recursos_tem_familia_e_todo_fluxo_tem_rota_no_catalogo()
    {
        // O enum de data[].type da API de Recursos 3.1.0.
        string[] tipos =
        [
            "ACCOUNT", "CREDIT_CARD_ACCOUNT", "LOAN", "FINANCING", "UNARRANGED_ACCOUNT_OVERDRAFT", "INVOICE_FINANCING",
            "BANK_FIXED_INCOME", "CREDIT_FIXED_INCOME", "VARIABLE_INCOME", "TREASURE_TITLE", "FUND", "EXCHANGE",
        ];
        Assert.All(tipos, t => Assert.NotNull(Familias.DoTipo(t)));
        Assert.Null(Familias.DoTipo("CUSTOMER"));
        Assert.Null(Familias.DoTipo(null));

        Assert.Equal(13, Familias.Tabela.Count);
        foreach (var linha in Familias.Tabela)
        {
            var rota = RotasDaColeta.Para(linha.Familia, linha.Fluxo);
            Assert.NotNull(rota);
            Assert.NotEmpty(Familias.TiposDa(linha.Familia));
            foreach (var caminho in new[] { rota.Caminho, rota.CaminhoRecente }.OfType<string>())
            {
                Assert.Contains(Catalogo.Operacoes, o => o.Api == rota.Api && o.Caminho == caminho && o.Metodo == "GET");
            }
        }
    }

    [Fact]
    public void A_periodicidade_padrao_de_todos_os_fluxos_cabe_na_cota()
    {
        Assert.Empty(CotaDosFluxos.Validar(ConfiguracaoDeFluxos.Padrao(), Catalogo, 0.2));
    }

    [Theory]
    [InlineData("renda_variavel", "transacoes", "P4D")]
    [InlineData("renda_fixa_bancaria", "transacoes", "P1D")]
    [InlineData("fundos", "transacoes", "P1D")]
    [InlineData("cambio", "eventos", "P4D")]
    [InlineData("financiamento", "pagamentos", "P4D")]
    [InlineData("adiantamento_a_depositantes", "pagamentos", "P1D")]
    [InlineData("direitos_creditorios", "pagamentos", "P2D")]
    public void Uma_periodicidade_acima_da_cota_e_recusada(string familia, string fluxo, string periodicidade)
    {
        var configuracao = new ConfiguracaoDeFluxos { Ligados = [new FluxoLigado(familia, fluxo, periodicidade)] };

        var falha = Assert.Single(CotaDosFluxos.Validar(configuracao, Catalogo, 0.2));

        Assert.Contains($"{familia}:{fluxo}", falha, StringComparison.Ordinal);
        Assert.Contains("RN17", falha, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("renda_fixa_bancaria")]
    [InlineData("renda_fixa_credito")]
    [InlineData("renda_variavel")]
    [InlineData("tesouro_direto")]
    [InlineData("fundos")]
    public void As_transacoes_de_investimento_andam_pela_data_coberta_como_as_da_conta(string familia)
    {
        var rota = RotasDaColeta.Para(familia, "transacoes")!;

        Assert.Equal(new Janela("/investments/{investmentId}/transactions", Hoje.AddMonths(-12), Hoje), CalculoDaJanela.Calcular(rota, null, Hoje));
        Assert.Equal(new Janela("/investments/{investmentId}/transactions-current", Hoje.AddDays(-6), Hoje), CalculoDaJanela.Calcular(rota, Hoje.AddDays(-6), Hoje));
        Assert.Equal(new Janela("/investments/{investmentId}/transactions", Hoje.AddDays(-7), Hoje), CalculoDaJanela.Calcular(rota, Hoje.AddDays(-7), Hoje));
        Assert.Equal("/investments/inv%2F1/transactions", RotasDaColeta.Preencher(rota.Caminho, rota.Parametro, "inv/1"));
        Assert.True(rota.Paginada);
        Assert.Equal("transactionId", rota.CampoDoId);
    }

    [Theory]
    [InlineData("financiamento", "pagamentos", false, "paymentId")]
    [InlineData("adiantamento_a_depositantes", "pagamentos", false, "paymentId")]
    [InlineData("direitos_creditorios", "pagamentos", false, "paymentId")]
    [InlineData("cambio", "eventos", true, "eventSequenceNumber")]
    public void Pagamentos_e_eventos_sao_fotos_sem_data(string familia, string fluxo, bool paginada, string campoDoId)
    {
        var rota = RotasDaColeta.Para(familia, fluxo)!;
        Assert.Equal((paginada, campoDoId), (rota.Paginada, rota.CampoDoId));

        var janela = CalculoDaJanela.Calcular(rota, Hoje.AddDays(-1), Hoje);

        Assert.Equal(new Janela(rota.Caminho, null, null), janela);
    }

    [Fact]
    public void Os_eventos_de_cambio_se_identificam_pelo_numero_de_sequencia()
    {
        using var pagina = JsonDocument.Parse("""
            {"data":[{"eventSequenceNumber":"493874649457","eventType":"1","eventDate":"2026-11-30"},{"eventSequenceNumber":"493874649458","eventType":"2","eventDate":"2026-11-30"}],
             "links":{"self":"x"},"meta":{"totalRecords":2,"totalPages":1}}
            """);

        var resumo = LeituraDaPagina.Ler(pagina.RootElement, RotasDaColeta.Para(Familias.Cambio, "eventos")!.CampoDoId);

        Assert.Equal(["493874649457", "493874649458"], resumo.Identificadores);
        Assert.Equal(2, resumo.TotalDeclarado);
    }

    [Fact]
    public void O_consentimento_com_todas_as_familias_ganha_um_fluxo_por_recurso()
    {
        var objeto = Fixtures.Mariana(EstadosDoConsentimento.Autorizado, expiraEm: Fixtures.Base.AddYears(1));
        var permissoes = new HashSet<string>(StringComparer.Ordinal) { "RESOURCES_READ" };
        var recursos = new List<RecursoDaApi>();
        foreach (var (tipo, familia, permissao, leitura) in TodasAsFamilias)
        {
            permissoes.Add(permissao);
            permissoes.Add(leitura);
            recursos.Add(new RecursoDaApi(tipo, $"recurso-{familia}", RecursoDaApi.Disponivel));
        }

        permissoes.Add("CREDIT_CARDS_ACCOUNTS_TRANSACTIONS_READ");
        objeto["permissoes"] = new JsonArray([.. permissoes.Select(p => (JsonNode)p)]);
        var consentimento = LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Fixtures.Pseudonimizacao()).Consentimento!;

        var plano = PlanoDeFluxos.Calcular(consentimento, recursos, ConfiguracaoDeFluxos.Padrao());

        var esperados = Familias.Tabela.Select(t => $"{t.Familia}:recurso-{t.Familia}:{t.Fluxo}").Order(StringComparer.Ordinal);
        var obtidos = plano.Where(f => f.Familia != Familias.Recursos).Select(f => $"{f.Familia}:{f.ResourceId}:{f.Fluxo}").Order(StringComparer.Ordinal);
        Assert.Equal(esperados, obtidos);
        Assert.All(plano, f => Assert.Equal(EstadosDoFluxo.Ativo, f.Estado));
        Assert.Equal("P6D", Assert.Single(plano, f => f.Familia == Familias.RendaVariavel).Periodicidade);
    }

    [Fact]
    public void Sem_a_permissao_de_pagamentos_o_financiamento_nao_ganha_fluxo()
    {
        var objeto = Fixtures.Mariana(EstadosDoConsentimento.Autorizado, expiraEm: Fixtures.Base.AddYears(1));
        objeto["permissoes"] = new JsonArray("RESOURCES_READ", "FINANCINGS_READ", "FINANCINGS_SCHEDULED_INSTALMENTS_READ");
        var consentimento = LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Fixtures.Pseudonimizacao()).Consentimento!;

        var plano = PlanoDeFluxos.Calcular(consentimento, [new RecursoDaApi("FINANCING", "contrato-1", RecursoDaApi.Disponivel)], ConfiguracaoDeFluxos.Padrao());

        Assert.Equal(Familias.Recursos, Assert.Single(plano).Familia);
    }
}
