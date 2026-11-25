using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Dominio.Agendamento;

/// <summary>O que o claim olha num fluxo (data-model, "Elegibilidade do claim").</summary>
public sealed record SituacaoDoFluxo
{
    public required string Estado { get; init; }

    public required bool ConsentimentoAutorizado { get; init; }

    public required bool RecursoDisponivel { get; init; }

    public DateTimeOffset? ExpiraEm { get; init; }

    public required DateTimeOffset ProximoVencimento { get; init; }

    public DateTimeOffset? LeaseAte { get; init; }
}

/// <summary>Quando um fluxo está na fila e quando o claim pode pegá-lo (RN11, RN20, RN23, FR-016).</summary>
public static class Elegibilidade
{
    /// <summary>
    /// Na fila: ativo, de consentimento <c>AUTHORISED</c> e não vencido, de recurso <c>AVAILABLE</c>. Não olha o
    /// vencimento do fluxo nem o lease.
    /// </summary>
    public static bool NaFila(SituacaoDoFluxo fluxo, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(fluxo);
        return fluxo.Estado == EstadosDoFluxo.Ativo
            && fluxo.ConsentimentoAutorizado
            && fluxo.RecursoDisponivel
            && (fluxo.ExpiraEm is not { } expira || expira > agora);
    }

    /// <summary>Pode ser pego agora: na fila, vencido e sem lease válido.</summary>
    public static bool PodeSerPego(SituacaoDoFluxo fluxo, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(fluxo);
        return NaFila(fluxo, agora)
            && fluxo.ProximoVencimento <= agora
            && (fluxo.LeaseAte is not { } lease || lease <= agora);
    }
}
