namespace OpenFinance.Coletor.Captura.Cota;

/// <summary>
/// A chave da cota (RN33): transmissora, endpoint (template oficial), objeto (recurso ou consentimento), cliente
/// (o <c>documentHash</c>, nunca o documento) e o mês civil de Brasília (<c>yyyyMM</c>).
/// </summary>
public sealed record ChaveDaCota(string Transmissora, string Endpoint, string Objeto, string Cliente, string Mes);

/// <summary>
/// Soma uma resposta 2XX de um produto, medida pelo gateway, ao consumo da cota da instituição (RN35, ADR-007).
/// Roda em segundo plano e nunca muda a chamada.
/// </summary>
public interface IContagemDeConsumo
{
    ValueTask ContarAsync(ChaveDaCota chave, CancellationToken cancellationToken);
}
