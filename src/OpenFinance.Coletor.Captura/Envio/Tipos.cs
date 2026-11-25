namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>Os dois ingestores (ADR-001).</summary>
public enum Destino
{
    ValidadorMqd,
    ValidadorPcm,
}

/// <summary>Motivos de descarte (RN66). O texto vai na métrica, no log e em <c>descartes</c>.</summary>
public enum MotivoDeDescarte
{
    FilaCheia,
    BufferCheio,
    RecusadoIngestor,
    LoteInvalido,
    EventoGrandeDemais,
    EnvioFalhou,
    ContextoIncompleto,
}

/// <summary>Textos dos motivos e dos destinos.</summary>
public static class Textos
{
    public static string Texto(this MotivoDeDescarte motivo) => motivo switch
    {
        MotivoDeDescarte.FilaCheia => "fila_cheia",
        MotivoDeDescarte.BufferCheio => "buffer_cheio",
        MotivoDeDescarte.RecusadoIngestor => "recusado_ingestor",
        MotivoDeDescarte.LoteInvalido => "lote_invalido",
        MotivoDeDescarte.EventoGrandeDemais => "evento_grande_demais",
        MotivoDeDescarte.ContextoIncompleto => "contexto_incompleto",
        _ => "envio_falhou",
    };

    public static string Texto(this Destino destino) => destino == Destino.ValidadorMqd ? "ValidadorMqd" : "ValidadorPcm";
}

/// <summary>Um evento à espera do envio a um destino (data-model.md).</summary>
public sealed class EventoNoBuffer
{
    public required Guid EventId { get; init; }

    public required Destino Destino { get; init; }

    public required string EventType { get; init; }

    /// <summary>A paginação do evento: o próximo do mesmo valor espera o aceite deste (RN65).</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Crescente por <see cref="CorrelationId"/>.</summary>
    public long Sequencia { get; init; }

    /// <summary>O JSON do evento, como vai no lote.</summary>
    public required ReadOnlyMemory<byte> Json { get; init; }

    public required DateTimeOffset ProducedAt { get; init; }

    public required DateTimeOffset GravadoEm { get; init; }

    /// <summary><see cref="GravadoEm"/> mais o prazo de envio (RN63).</summary>
    public required DateTimeOffset PrazoAte { get; init; }

    public int Tentativas { get; set; }

    public DateTimeOffset ProximaTentativaEm { get; set; }

    public int Bytes => Json.Length;
}

/// <summary>Limites de um lote: quantidade e tamanho do JSON antes da compressão.</summary>
public sealed record LimitesDoLote(int MaxEventos, long MaxBytes);

/// <summary>O <c>environment</c> e o <c>producer</c> que todo evento leva (RN09, FR-005).</summary>
public sealed record IdentidadeDoProdutor(string Environment, string Producer);
