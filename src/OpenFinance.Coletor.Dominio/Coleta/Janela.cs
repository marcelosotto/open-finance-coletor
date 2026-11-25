namespace OpenFinance.Coletor.Dominio.Coleta;

/// <summary>O fuso das datas da coleta e do mês da cota: Brasília, sem horário de verão (PA02).</summary>
public static class FusoDaColeta
{
    public static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    /// <summary>O dia de hoje em Brasília.</summary>
    public static DateOnly Hoje(DateTimeOffset agora) => DateOnly.FromDateTime(agora.ToOffset(Brasilia).DateTime);
}

/// <summary>
/// A rota oficial de um fluxo (RN13, RN14, tabela de fluxos): a API, o caminho com o parâmetro do recurso, a
/// variante recente, os nomes dos filtros de data e o campo que identifica cada registro.
/// </summary>
public sealed record RotaDoFluxo(
    string Api,
    string Caminho,
    string? Parametro,
    string? CaminhoRecente,
    string? FiltroDe,
    string? FiltroAte,
    bool Paginada,
    string CampoDoId);

/// <summary>As rotas da coleta, por família e fluxo (research R9).</summary>
public static class RotasDaColeta
{
    private static readonly Dictionary<string, RotaDoFluxo> Rotas = new(StringComparer.Ordinal)
    {
        ["contas:transacoes"] = new("accounts", "/accounts/{accountId}/transactions", "accountId", "/accounts/{accountId}/transactions-current", "fromBookingDate", "toBookingDate", true, "transactionId"),
        ["cartao:transacoes"] = new("credit-cards-accounts", "/accounts/{creditCardAccountId}/transactions", "creditCardAccountId", "/accounts/{creditCardAccountId}/transactions-current", "fromTransactionDate", "toTransactionDate", true, "transactionId"),
        ["cartao:faturas"] = new("credit-cards-accounts", "/accounts/{creditCardAccountId}/bills", "creditCardAccountId", null, "fromDueDate", "toDueDate", true, "billId"),
        ["emprestimo:pagamentos"] = new("loans", "/contracts/{contractId}/payments", "contractId", null, null, null, false, "paymentId"),
        ["recursos:recursos"] = new("resources", "/resources", null, null, null, null, true, "resourceId"),
    };

    /// <summary>A rota da família e do fluxo, ou nula para um fluxo fora da tabela.</summary>
    public static RotaDoFluxo? Para(string familia, string fluxo) => Rotas.GetValueOrDefault($"{familia}:{fluxo}");

    /// <summary>O caminho com o recurso no lugar do parâmetro, escapado para a URL.</summary>
    public static string Preencher(string caminho, string? parametro, string resourceId)
    {
        ArgumentNullException.ThrowIfNull(caminho);
        return parametro is null ? caminho : caminho.Replace("{" + parametro + "}", Uri.EscapeDataString(resourceId), StringComparison.Ordinal);
    }
}

/// <summary>O trecho a coletar: o caminho (template oficial) e o par de datas, ou nenhuma data numa foto.</summary>
public sealed record Janela(string Caminho, DateOnly? De, DateOnly? Ate);

/// <summary>A janela sai da data coberta (RN13 a RN15).</summary>
public static class CalculoDaJanela
{
    public const int MesesSemDataCoberta = 12;
    public const int DiasDaVarianteRecente = 6;

    public static Janela Calcular(RotaDoFluxo rota, DateOnly? dataCoberta, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(rota);
        if (rota.FiltroDe is null)
        {
            return new Janela(rota.Caminho, null, null);
        }

        if (dataCoberta is not { } coberta)
        {
            return new Janela(rota.Caminho, hoje.AddMonths(-MesesSemDataCoberta), hoje);
        }

        // O dia coberto entra de novo, porque ele pode não ter terminado (RN15).
        var recente = rota.CaminhoRecente is not null && coberta >= hoje.AddDays(-DiasDaVarianteRecente);
        return new Janela(recente ? rota.CaminhoRecente! : rota.Caminho, coberta, hoje);
    }
}
