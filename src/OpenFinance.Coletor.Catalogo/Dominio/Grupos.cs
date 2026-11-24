namespace OpenFinance.Coletor.Catalogo.Dominio;

/// <summary>Agrupamento das famílias no portal oficial (glossário: Família e Grupo).</summary>
internal static class Grupos
{
    public const string OperacoesDeCredito = "Operações de Crédito";
    public const string Investimentos = "Investimentos";

    private static readonly Dictionary<string, string> PorFamilia = new(StringComparer.Ordinal)
    {
        ["Consentimento"] = "Consentimento",
        ["Recursos"] = "Recursos",
        ["Dados Cadastrais"] = "Dados Cadastrais",
        ["Contas"] = "Contas",
        ["Cartão de Crédito"] = "Cartão de Crédito",
        ["Empréstimo"] = OperacoesDeCredito,
        ["Financiamento"] = OperacoesDeCredito,
        ["Adiantamento a Depositantes"] = OperacoesDeCredito,
        ["Direitos Creditórios Descontados"] = OperacoesDeCredito,
        ["Renda Fixa Bancária"] = Investimentos,
        ["Renda Fixa Crédito"] = Investimentos,
        ["Renda Variável"] = Investimentos,
        ["Tesouro Direto"] = Investimentos,
        ["Fundos"] = Investimentos,
        ["Câmbio"] = "Câmbio",
    };

    /// <summary>O grupo da família, ou nulo se a família não é conhecida.</summary>
    public static string? De(string familia) => PorFamilia.GetValueOrDefault(familia);
}
