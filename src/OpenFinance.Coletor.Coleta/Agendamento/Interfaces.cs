namespace OpenFinance.Coletor.Coleta.Agendamento;

/// <summary>Um fluxo pego por claim, com o lease desta instância (FR-016, FR-017).</summary>
public sealed record FluxoPego(
    string Id,
    string Transmissora,
    string ConsentId,
    string Familia,
    string ResourceId,
    string Fluxo,
    string Periodicidade,
    string LeaseDono,
    long LeaseNumero,
    DateOnly? DataCoberta = null,
    int FalhasSeguidas = 0,
    DateTimeOffset? CriadoEm = null);

/// <summary>
/// O desfecho que a execução devolve (spec 005, FR-007), com o próximo vencimento (nulo: a periodicidade), a data
/// coberta nova (nula: não muda), a paginação e o código da falha. A <see cref="Reacao"/> é a decisão da política de
/// desfecho (spec 006), posta pelo laço antes de gravar; sem ela, a gravação só agenda.
/// </summary>
public sealed record ResultadoDaExecucao(
    string Desfecho,
    DateTimeOffset? ProximoVencimento = null,
    DateOnly? DataCoberta = null,
    string? CorrelationId = null,
    string? CodigoDeErro = null,
    OpenFinance.Coletor.Dominio.Coleta.ReacaoAoDesfecho? Reacao = null,
    string? Endpoint = null,
    OpenFinance.Coletor.Dominio.Coleta.UltimaFalha? Falha = null);

/// <summary>
/// A execução de um fluxo (FR-021). A spec 005 entrega a implementação real; sem uma registrada, o agendador não
/// sobe. O token de cancelamento cai quando a instância perde o lease ou o processo para.
/// </summary>
public interface IExecucaoDeFluxo
{
    Task<ResultadoDaExecucao> ExecutarAsync(FluxoPego fluxo, CancellationToken cancellationToken);
}
