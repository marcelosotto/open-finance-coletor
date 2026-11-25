using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Fluxos;

/// <summary>Os fluxos da coleta ativa, um documento por recurso × fluxo (research R4).</summary>
public interface IRepositorioDeFluxos
{
    /// <summary>Cria os que faltam e atualiza a disponibilidade dos que existem. Nunca duplica (FR-014).</summary>
    Task GarantirAsync(IReadOnlyCollection<FluxoDesejado> fluxos, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>
    /// Leva aos fluxos a versão nova do consentimento: autorizado, expiração e, em <c>REJECTED</c> ou vencido, o
    /// bloqueio com o motivo (FR-013). Devolve quantos fluxos mudaram.
    /// </summary>
    Task<long> AtualizarConsentimentoAsync(Consentimento consentimento, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Bloqueia com <c>consentimento_vencido</c> os fluxos com <c>expiraEm</c> até <paramref name="ate"/> (FR-013).</summary>
    Task<long> BloquearVencidosAsync(DateTimeOffset ate, CancellationToken cancellationToken);
}
