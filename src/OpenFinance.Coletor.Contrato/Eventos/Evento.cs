using System.Text.Json.Serialization;

namespace OpenFinance.Coletor.Contrato.Eventos;

/// <summary>Versão do contrato de envio que esta biblioteca produz (docs/01-requisitos/contrato-de-envio.md).</summary>
public static class VersaoDoContrato
{
    public const string Atual = "0.5.0";
}

/// <summary>Valores de <c>eventType</c>.</summary>
public static class TiposDeEvento
{
    public const string ChamadaCapturada = "chamada.capturada";
    public const string RespostaCapturada = "resposta.capturada";
    public const string PaginacaoConcluida = "paginacao.concluida";

    public static IReadOnlyList<string> Todos { get; } = [ChamadaCapturada, RespostaCapturada, PaginacaoConcluida];
}

/// <summary>Valores de <c>source</c>.</summary>
public static class Origens
{
    public const string Trafego = "trafego";
    public const string Coleta = "coleta";
    public const string Carga = "carga";
}

/// <summary>Valores de <c>role</c>, como no reporte oficial da PCM.</summary>
public static class Papeis
{
    public const string Client = "CLIENT";
    public const string Server = "SERVER";
}

/// <summary>Valores de <c>outcome</c>.</summary>
public static class Desfechos
{
    public const string Response = "response";
    public const string Timeout = "timeout";
    public const string ConnectionFailure = "connection-failure";
    public const string CancelledBeforeSend = "cancelled-before-send";
}

/// <summary>Valores de <c>statusOrigin</c>.</summary>
public static class OrigensDoStatus
{
    public const string Counterparty = "counterparty";
    public const string Intermediary = "intermediary";
}

/// <summary>Envelope comum de todo evento do contrato de envio.</summary>
public abstract record Evento
{
    public required Guid EventId { get; init; }

    public abstract string EventType { get; }

    public string SchemaVersion { get; init; } = VersaoDoContrato.Atual;

    public required string Source { get; init; }

    public required string Environment { get; init; }

    public required string Producer { get; init; }

    public required DateTimeOffset ProducedAt { get; init; }

    /// <summary>A paginação deste evento, que define a ordem de envio (RN65). Vazio fora de uma paginação.</summary>
    [JsonIgnore]
    public abstract string? ChaveDeOrdem { get; }
}
