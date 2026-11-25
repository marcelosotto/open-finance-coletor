namespace OpenFinance.Coletor.Dominio.Consentimentos;

/// <summary>Os estados oficiais do consentimento, como na API de Consentimentos.</summary>
public static class EstadosDoConsentimento
{
    public const string AguardandoAutorizacao = "AWAITING_AUTHORISATION";
    public const string Autorizado = "AUTHORISED";
    public const string Rejeitado = "REJECTED";

    public static bool Valido(string? estado) =>
        estado is AguardandoAutorizacao or Autorizado or Rejeitado;
}

/// <summary>O <c>rejection</c> oficial: quem rejeitou e o código do motivo (RN18).</summary>
public sealed record Rejeicao(string RejectedBy, string ReasonCode);

/// <summary>Uma conta do consentimento, só com o pseudônimo (RN76). O número em claro nunca fica aqui.</summary>
public sealed record ContaDoConsentimento(string AccountId, string AccountHash);

/// <summary>
/// A cópia mínima de um consentimento, já lida do contrato e pseudonimizada (FR-002). Não traz documento nem
/// conta em claro.
/// </summary>
public sealed record Consentimento
{
    public required string ConsentId { get; init; }

    public required Guid ServerOrgId { get; init; }

    public required string EndpointUriPrefix { get; init; }

    public required string Estado { get; init; }

    public required IReadOnlyList<string> Permissoes { get; init; }

    public DateTimeOffset? ExpiraEm { get; init; }

    public required DateTimeOffset AtualizadoEm { get; init; }

    public Rejeicao? Rejeicao { get; init; }

    public required string DocumentHash { get; init; }

    public required string VersaoDaChave { get; init; }

    public IReadOnlyList<ContaDoConsentimento> Contas { get; init; } = [];

    /// <summary>Autorizado e não vencido no instante dado.</summary>
    public bool AtivoEm(DateTimeOffset agora) =>
        Estado == EstadosDoConsentimento.Autorizado && !VencidoEm(agora);

    /// <summary>Vencido no instante dado: tem expiração e ela já passou.</summary>
    public bool VencidoEm(DateTimeOffset agora) => ExpiraEm is { } expira && expira <= agora;
}

/// <summary>Um pseudônimo calculado: o hash e a versão da chave.</summary>
public sealed record PseudonimoCalculado(string Hash, string Versao);

/// <summary>
/// O cálculo do pseudônimo, visto pelo domínio. O host liga ao componente de pseudônimo, o único que lê a
/// chave (princípio VI, ADR-009).
/// </summary>
public interface IPseudonimizacao
{
    PseudonimoCalculado? Documento(string? documento);

    PseudonimoCalculado? Conta(string? compeCode, string? branchCode, string? number, string? checkDigit);
}
