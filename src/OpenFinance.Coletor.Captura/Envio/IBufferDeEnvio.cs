namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>
/// Onde o evento espera o envio (ADR-005, C4 — Envio). Há duas implementações: em memória, na
/// biblioteca, e durável, no MongoDB, em <c>Infra</c>. O enviador é o mesmo para as duas (FR-021).
/// Para cada destino, um único enviador chama os métodos de reserva, confirmação, descarte e devolução.
/// </summary>
public interface IBufferDeEnvio
{
    /// <summary>Grava o evento. Devolve o motivo quando o evento foi para o descarte, ou nulo quando entrou.</summary>
    ValueTask<MotivoDeDescarte?> GravarAsync(EventoNoBuffer item, CancellationToken cancellationToken);

    /// <summary>
    /// Reserva o próximo lote do destino: eventos com a tentativa vencida, na ordem de chegada, respeitando
    /// a ordem por paginação (RN65) e os limites. Vazio quando não há lote para sair agora.
    /// </summary>
    ValueTask<IReadOnlyList<EventoNoBuffer>> ReservarLoteAsync(Destino destino, LimitesDoLote limites, TimeSpan maxEspera, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Tira do buffer os eventos aceitos e registra o aceite.</summary>
    ValueTask ConfirmarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> aceitos, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Tira do buffer os eventos que não vão chegar e registra o descarte.</summary>
    ValueTask DescartarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> itens, MotivoDeDescarte motivo, string? motivoDoIngestor, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Solta a reserva dos eventos, para nova tentativa em <paramref name="proximaTentativa"/>.</summary>
    ValueTask DevolverAsync(Destino destino, IReadOnlyList<EventoNoBuffer> itens, DateTimeOffset proximaTentativa, CancellationToken cancellationToken);

    /// <summary>Os eventos não reservados que passaram do prazo de envio (RN63).</summary>
    ValueTask<IReadOnlyList<EventoNoBuffer>> VencidosAsync(Destino destino, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Quantos eventos do destino estão no buffer.</summary>
    ValueTask<long> TamanhoAsync(Destino destino, CancellationToken cancellationToken);
}
