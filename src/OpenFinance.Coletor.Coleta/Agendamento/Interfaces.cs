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
    long LeaseNumero);

/// <summary>O desfecho que a execução devolve. A spec 005 define os valores.</summary>
public sealed record ResultadoDaExecucao(string Desfecho);

/// <summary>
/// A execução de um fluxo (FR-021). A spec 005 entrega a implementação real; sem uma registrada, o agendador não
/// sobe. O token de cancelamento cai quando a instância perde o lease ou o processo para.
/// </summary>
public interface IExecucaoDeFluxo
{
    Task<ResultadoDaExecucao> ExecutarAsync(FluxoPego fluxo, CancellationToken cancellationToken);
}
