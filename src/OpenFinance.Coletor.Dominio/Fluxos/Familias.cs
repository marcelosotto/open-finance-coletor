namespace OpenFinance.Coletor.Dominio.Fluxos;

/// <summary>Um item da API de Recursos oficial: <c>type</c>, <c>resourceId</c> e <c>status</c> (RN11).</summary>
public sealed record RecursoDaApi(string Tipo, string ResourceId, string Status)
{
    public const string Disponivel = "AVAILABLE";

    public bool EstaDisponivel => Status == Disponivel;
}

/// <summary>Um fluxo da tabela de fluxos da coleta ativa, com a permissão oficial que ele exige (RN12).</summary>
public sealed record FluxoDaTabela(string Familia, string Fluxo, string Permissao, string PeriodicidadePadrao)
{
    public string Chave => $"{Familia}:{Fluxo}";
}

/// <summary>
/// As famílias da coleta ativa, com o <c>type</c> da API de Recursos e as permissões oficiais (RN11, RN12, tabela de
/// fluxos). Dados Cadastrais não aparecem em Recursos e não têm fluxo de recurso.
/// </summary>
public static class Familias
{
    public const string Recursos = "recursos";
    public const string Contas = "contas";
    public const string Cartao = "cartao";
    public const string Emprestimo = "emprestimo";
    public const string Financiamento = "financiamento";
    public const string AdiantamentoADepositantes = "adiantamento_a_depositantes";
    public const string DireitosCreditorios = "direitos_creditorios";
    public const string Cambio = "cambio";
    public const string RendaFixaBancaria = "renda_fixa_bancaria";
    public const string RendaFixaCredito = "renda_fixa_credito";
    public const string RendaVariavel = "renda_variavel";
    public const string TesouroDireto = "tesouro_direto";
    public const string Fundos = "fundos";

    public const string PermissaoDeRecursos = "RESOURCES_READ";

    /// <summary>O fluxo <c>recursos</c> de cada consentimento, que consulta a API de Recursos (FR-010).</summary>
    public static readonly FluxoDaTabela FluxoDeRecursos = new(Recursos, Recursos, PermissaoDeRecursos, "P1D");

    /// <summary>
    /// A tabela de fluxos da RN12, sem o fluxo <c>recursos</c>, que não é configurável. A periodicidade padrão cabe no
    /// teto da coleta (20%) da cota mensal do endpoint que a rotina usa (RN17, RN33). Os investimentos não têm
    /// permissão própria de transações: a permissão do fluxo é a de leitura da família (API de Consentimentos 3.3.1).
    /// </summary>
    public static readonly IReadOnlyList<FluxoDaTabela> Tabela =
    [
        new(Contas, "transacoes", "ACCOUNTS_TRANSACTIONS_READ", "P1D"),
        new(Cartao, "transacoes", "CREDIT_CARDS_ACCOUNTS_TRANSACTIONS_READ", "P6D"),
        new(Cartao, "faturas", "CREDIT_CARDS_ACCOUNTS_BILLS_READ", "P1M"),
        new(Emprestimo, "pagamentos", "LOANS_PAYMENTS_READ", "P7D"),
        new(Financiamento, "pagamentos", "FINANCINGS_PAYMENTS_READ", "P7D"),
        new(AdiantamentoADepositantes, "pagamentos", "UNARRANGED_ACCOUNTS_OVERDRAFT_PAYMENTS_READ", "P7D"),
        new(DireitosCreditorios, "pagamentos", "INVOICE_FINANCINGS_PAYMENTS_READ", "P7D"),
        new(Cambio, "eventos", "EXCHANGES_READ", "P7D"),
        new(RendaFixaBancaria, "transacoes", "BANK_FIXED_INCOMES_READ", "P2D"),
        new(RendaFixaCredito, "transacoes", "CREDIT_FIXED_INCOMES_READ", "P2D"),
        new(RendaVariavel, "transacoes", "VARIABLE_INCOMES_READ", "P6D"),
        new(TesouroDireto, "transacoes", "TREASURE_TITLES_READ", "P2D"),
        new(Fundos, "transacoes", "FUNDS_READ", "P2D"),
    ];

    /// <summary>O <c>type</c> da API de Recursos 3.1.0 de cada família.</summary>
    private static readonly Dictionary<string, string> PorTipo = new(StringComparer.Ordinal)
    {
        ["ACCOUNT"] = Contas,
        ["CREDIT_CARD_ACCOUNT"] = Cartao,
        ["LOAN"] = Emprestimo,
        ["FINANCING"] = Financiamento,
        ["UNARRANGED_ACCOUNT_OVERDRAFT"] = AdiantamentoADepositantes,
        ["INVOICE_FINANCING"] = DireitosCreditorios,
        ["EXCHANGE"] = Cambio,
        ["BANK_FIXED_INCOME"] = RendaFixaBancaria,
        ["CREDIT_FIXED_INCOME"] = RendaFixaCredito,
        ["VARIABLE_INCOME"] = RendaVariavel,
        ["TREASURE_TITLE"] = TesouroDireto,
        ["FUND"] = Fundos,
    };

    /// <summary>A permissão oficial de leitura de cada família (API de Consentimentos 3.3.1).</summary>
    private static readonly Dictionary<string, string> LeituraDaFamilia = new(StringComparer.Ordinal)
    {
        [Contas] = "ACCOUNTS_READ",
        [Cartao] = "CREDIT_CARDS_ACCOUNTS_READ",
        [Emprestimo] = "LOANS_READ",
        [Financiamento] = "FINANCINGS_READ",
        [AdiantamentoADepositantes] = "UNARRANGED_ACCOUNTS_OVERDRAFT_READ",
        [DireitosCreditorios] = "INVOICE_FINANCINGS_READ",
        [Cambio] = "EXCHANGES_READ",
        [RendaFixaBancaria] = "BANK_FIXED_INCOMES_READ",
        [RendaFixaCredito] = "CREDIT_FIXED_INCOMES_READ",
        [RendaVariavel] = "VARIABLE_INCOMES_READ",
        [TesouroDireto] = "TREASURE_TITLES_READ",
        [Fundos] = "FUNDS_READ",
    };

    /// <summary>A família do <c>type</c> da API de Recursos, ou nula para um tipo sem fluxo na tabela.</summary>
    public static string? DoTipo(string? tipo) => tipo is not null && PorTipo.TryGetValue(tipo, out var familia) ? familia : null;

    /// <summary>Os <c>type</c> da API de Recursos de uma família.</summary>
    public static IReadOnlyList<string> TiposDa(string familia)
    {
        var tipos = new List<string>();
        foreach (var (tipo, daFamilia) in PorTipo)
        {
            if (daFamilia == familia)
            {
                tipos.Add(tipo);
            }
        }

        return tipos;
    }

    /// <summary>O consentimento permite ler a família.</summary>
    public static bool Permitida(string familia, IReadOnlyCollection<string> permissoes)
    {
        ArgumentNullException.ThrowIfNull(permissoes);
        return LeituraDaFamilia.TryGetValue(familia, out var leitura) && permissoes.Contains(leitura);
    }

    /// <summary>O fluxo da tabela pela família e pelo nome, ou nulo.</summary>
    public static FluxoDaTabela? Fluxo(string familia, string fluxo)
    {
        for (var i = 0; i < Tabela.Count; i++)
        {
            if (Tabela[i].Familia == familia && Tabela[i].Fluxo == fluxo)
            {
                return Tabela[i];
            }
        }

        return null;
    }
}
