namespace OpenFinance.Coletor.Contrato;

/// <summary>
/// Corpo do 202 ou do 400 do ingestor: os eventos recusados por posição, a partir de 0
/// (contrato de envio, D19). Sem <see cref="Rejected"/>, um 202 é aceite inteiro.
/// </summary>
public sealed record RespostaDoIngestor(IReadOnlyList<Recusa>? Rejected);

/// <summary>Um evento recusado: a posição no lote e o motivo.</summary>
public sealed record Recusa(int Index, string Reason);
