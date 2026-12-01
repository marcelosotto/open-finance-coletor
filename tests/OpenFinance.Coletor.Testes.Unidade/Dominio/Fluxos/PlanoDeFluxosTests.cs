using System.Text.Json.Nodes;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Fluxos;

/// <summary>Os fluxos que devem existir para um consentimento (T035, FR-010, FR-011, RN11, RN12).</summary>
public class PlanoDeFluxosTests
{
    private static readonly ConfiguracaoDeFluxos Padrao = ConfiguracaoDeFluxos.Padrao();

    private static Consentimento Consentimento(string estado = EstadosDoConsentimento.Autorizado, params string[] permissoes)
    {
        var objeto = Fixtures.Mariana(estado, expiraEm: Fixtures.Base.AddYears(1));
        if (permissoes.Length > 0)
        {
            objeto["permissoes"] = new JsonArray([.. permissoes.Select(p => (JsonNode)p)]);
        }

        return LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Fixtures.Pseudonimizacao()).Consentimento!;
    }

    [Fact]
    public void O_authorised_com_resources_read_ganha_o_fluxo_recursos()
    {
        var plano = PlanoDeFluxos.Calcular(Consentimento(), null, Padrao);

        var recursos = Assert.Single(plano);
        Assert.Equal($"{Fixtures.BancoEstavel}:recursos:urn:bancoestavel:MARIANA01:recursos", recursos.Id);
        Assert.True(recursos.ConsentimentoAutorizado);
        Assert.True(recursos.RecursoDisponivel);
        Assert.Equal("P1D", recursos.Periodicidade);
        Assert.Equal(Fixtures.Base.AddYears(1), recursos.ExpiraEm);
    }

    [Fact]
    public void Sem_resources_read_ou_sem_authorised_nao_ha_fluxo_recursos()
    {
        Assert.Empty(PlanoDeFluxos.Calcular(Consentimento(EstadosDoConsentimento.Autorizado, "ACCOUNTS_READ"), null, Padrao));
        Assert.Empty(PlanoDeFluxos.Calcular(Consentimento(EstadosDoConsentimento.AguardandoAutorizacao), null, Padrao));
    }

    [Fact]
    public void A_conta_available_com_transacoes_ligado_ganha_o_fluxo()
    {
        var plano = PlanoDeFluxos.Calcular(Consentimento(), [new RecursoDaApi("ACCOUNT", "conta-mariana-1", "AVAILABLE")], Padrao);

        var transacoes = Assert.Single(plano, f => f.Fluxo == "transacoes");
        Assert.Equal($"{Fixtures.BancoEstavel}:contas:conta-mariana-1:transacoes", transacoes.Id);
        Assert.True(transacoes.RecursoDisponivel);
        Assert.Equal("AVAILABLE", transacoes.StatusDoRecurso);
        Assert.Equal(EstadosDoFluxo.Ativo, transacoes.Estado);
    }

    [Theory]
    [InlineData(EstadosDoConsentimento.Autorizado, "AVAILABLE", true, true)]
    [InlineData(EstadosDoConsentimento.Autorizado, "TEMPORARILY_UNAVAILABLE", true, false)]
    [InlineData(EstadosDoConsentimento.Rejeitado, "AVAILABLE", false, true)]
    public void O_fluxo_copia_o_estado_do_consentimento_e_do_recurso(string estado, string status, bool autorizado, bool disponivel)
    {
        var plano = PlanoDeFluxos.Calcular(Consentimento(estado), [new RecursoDaApi("ACCOUNT", "conta-mariana-1", status)], Padrao);

        var transacoes = Assert.Single(plano, f => f.Fluxo == "transacoes");
        Assert.Equal(autorizado, transacoes.ConsentimentoAutorizado);
        Assert.Equal(disponivel, transacoes.RecursoDisponivel);
    }

    [Fact]
    public void Cada_familia_gera_os_fluxos_ligados_dela_pelas_permissoes()
    {
        var consentimento = Consentimento(
            EstadosDoConsentimento.Autorizado,
            "RESOURCES_READ",
            "CREDIT_CARDS_ACCOUNTS_READ",
            "CREDIT_CARDS_ACCOUNTS_TRANSACTIONS_READ",
            "CREDIT_CARDS_ACCOUNTS_BILLS_READ",
            "LOANS_READ",
            "LOANS_PAYMENTS_READ");

        var plano = PlanoDeFluxos.Calcular(
            consentimento,
            [
                new RecursoDaApi("CREDIT_CARD_ACCOUNT", "cartao-1", "AVAILABLE"),
                new RecursoDaApi("LOAN", "contrato-1", "AVAILABLE"),
                new RecursoDaApi("ACCOUNT", "conta-sem-permissao", "AVAILABLE"),
                new RecursoDaApi("FINANCING", "financiamento-sem-permissao", "AVAILABLE"),
                new RecursoDaApi("CUSTOMER", "fora-da-tabela", "AVAILABLE"),
            ],
            Padrao);

        Assert.Equal(
            ["cartao:faturas", "cartao:transacoes", "emprestimo:pagamentos", "recursos:recursos"],
            plano.Select(f => $"{f.Familia}:{f.Fluxo}").Order(StringComparer.Ordinal));
        Assert.Equal("P1M", plano.Single(f => f.Fluxo == "faturas").Periodicidade);
    }

    [Fact]
    public void Sem_a_permissao_do_fluxo_o_fluxo_nao_nasce()
    {
        var plano = PlanoDeFluxos.Calcular(
            Consentimento(EstadosDoConsentimento.Autorizado, "ACCOUNTS_READ"),
            [new RecursoDaApi("ACCOUNT", "conta-1", "AVAILABLE")],
            Padrao);

        Assert.Empty(plano);
    }

    [Fact]
    public void So_permissoes_cadastrais_nao_geram_fluxo_de_recurso()
    {
        var plano = PlanoDeFluxos.Calcular(
            Consentimento(EstadosDoConsentimento.Autorizado, "CUSTOMERS_PERSONAL_IDENTIFICATIONS_READ", "CUSTOMERS_PERSONAL_ADITTIONALINFO_READ"),
            [],
            Padrao);

        Assert.Empty(plano);
    }

    [Fact]
    public void Fluxo_desligado_nao_entra_no_plano()
    {
        var soFaturas = new ConfiguracaoDeFluxos { Ligados = [new FluxoLigado("cartao", "faturas", "P1M")], PeriodicidadeDeRecursos = "P2D" };

        var plano = PlanoDeFluxos.Calcular(
            Consentimento(EstadosDoConsentimento.Autorizado, "RESOURCES_READ", "ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ"),
            [new RecursoDaApi("ACCOUNT", "conta-1", "AVAILABLE")],
            soFaturas);

        Assert.Equal("P2D", Assert.Single(plano).Periodicidade);
    }

    [Fact]
    public void A_configuracao_padrao_e_a_tabela_toda_e_valida()
    {
        Assert.Equal(Familias.Tabela.Count, Padrao.Ligados.Count);
        Assert.Equal(13, Padrao.Ligados.Count);
        Assert.Empty(Padrao.Validar());
        Assert.NotNull(Padrao.Ligado("contas", "transacoes"));
        Assert.Null(Padrao.Ligado("contas", "faturas"));
    }

    [Fact]
    public void A_configuracao_invalida_nomeia_cada_problema()
    {
        var invalida = new ConfiguracaoDeFluxos
        {
            Ligados =
            [
                new FluxoLigado("recursos", "recursos", "P1D"),
                new FluxoLigado("contas", "faturas", "P1D"),
                new FluxoLigado("cartao", "faturas", "toda hora"),
                new FluxoLigado("cartao", "faturas", "P1M"),
            ],
            PeriodicidadeDeRecursos = "nunca",
        };

        var falhas = invalida.Validar();

        Assert.Contains(falhas, f => f.Contains("recursos não se liga", StringComparison.Ordinal));
        Assert.Contains(falhas, f => f.Contains("contas:faturas não está na tabela", StringComparison.Ordinal));
        Assert.Contains(falhas, f => f.Contains("periodicidade de cartao:faturas", StringComparison.Ordinal));
        Assert.Contains(falhas, f => f.Contains("cartao:faturas está repetido", StringComparison.Ordinal));
        Assert.Contains(falhas, f => f.Contains("fluxo recursos é inválida", StringComparison.Ordinal));
    }

    [Fact]
    public void As_familias_sabem_os_tipos_e_as_permissoes()
    {
        Assert.Equal(["ACCOUNT"], Familias.TiposDa(Familias.Contas));
        Assert.Empty(Familias.TiposDa("dados-cadastrais"));
        Assert.Null(Familias.DoTipo(null));
        Assert.Equal(Familias.DireitosCreditorios, Familias.DoTipo("INVOICE_FINANCING"));
        Assert.Null(Familias.DoTipo("CUSTOMER"));
        Assert.False(Familias.Permitida("dados-cadastrais", ["ACCOUNTS_READ"]));
        Assert.Equal("cartao:faturas", Familias.Fluxo("cartao", "faturas")!.Chave);
        Assert.Equal("cartao:faturas", new FluxoLigado("cartao", "faturas", "P1M").Chave);
    }

    [Fact]
    public void O_plano_exige_consentimento_e_configuracao()
    {
        Assert.Throws<ArgumentNullException>(() => PlanoDeFluxos.Calcular(null!, null, Padrao));
        Assert.Throws<ArgumentNullException>(() => PlanoDeFluxos.Calcular(Consentimento(), null, null!));
        Assert.Throws<ArgumentNullException>(() => Familias.Permitida("contas", null!));
    }

    [Theory]
    [InlineData("accounts:v1", true)]
    [InlineData("credit-cards-accounts:v12", true)]
    [InlineData("accounts", false)]
    [InlineData(":v1", false)]
    [InlineData("accounts:v", false)]
    [InlineData("accounts:1", false)]
    [InlineData("accounts:vx", false)]
    [InlineData("accounts:v1a", false)]
    [InlineData(null, false)]
    public void A_versao_desligada_segue_o_formato_api_vN(string? versao, bool valida)
    {
        var configuracao = Padrao with { VersoesDesligadas = [versao!] };

        Assert.Equal(valida, configuracao.Validar().Count == 0);
    }

    [Fact]
    public void A_versao_desligada_e_reconhecida_sem_diferenca_de_caixa()
    {
        var configuracao = Padrao with { VersoesDesligadas = ["Accounts:V1", "credit-cards-accounts:v2"] };

        Assert.True(configuracao.VersaoDesligada("accounts", "v1"));
        Assert.True(configuracao.VersaoDesligada("credit-cards-accounts", "v2"));
        Assert.False(configuracao.VersaoDesligada("accounts", "v2"));
        Assert.False(Padrao.VersaoDesligada("accounts", "v1"));
    }
}
