using OpenFinance.Coletor.Captura.Envio;

namespace OpenFinance.Coletor.Testes.Unidade.Envio;

/// <summary>Itens de buffer para os testes das políticas.</summary>
internal static class Itens
{
    public static readonly DateTimeOffset Zero = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    public static EventoNoBuffer Item(
        string? correlationId = null, int bytes = 100, string eventType = "resposta.capturada", DateTimeOffset? gravadoEm = null, Destino destino = Destino.ValidadorMqd)
    {
        var quando = gravadoEm ?? Zero;
        return new EventoNoBuffer
        {
            EventId = Guid.NewGuid(),
            Destino = destino,
            EventType = eventType,
            CorrelationId = correlationId,
            Json = new byte[bytes],
            ProducedAt = quando,
            GravadoEm = quando,
            PrazoAte = quando + TimeSpan.FromMinutes(15),
            ProximaTentativaEm = quando,
        };
    }

    public static List<EventoNoBuffer> Varios(int quantidade, int bytes = 100) => [.. Enumerable.Range(0, quantidade).Select(_ => Item(bytes: bytes))];
}
