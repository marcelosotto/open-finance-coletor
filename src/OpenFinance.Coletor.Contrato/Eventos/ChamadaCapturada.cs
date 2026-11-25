using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenFinance.Coletor.Contrato.Eventos;

/// <summary>
/// <c>chamada.capturada</c>: uma medição por chamada, para o Validador PCM. Só metadados: não há
/// propriedade de corpo, query string, URL nem documento (RN73).
/// </summary>
public sealed record ChamadaCapturada : Evento
{
    public override string EventType => TiposDeEvento.ChamadaCapturada;

    public required string Role { get; init; }

    public required Guid FapiInteractionId { get; init; }

    /// <summary>UUID ou vazio.</summary>
    public string ReceivedFapiInteractionId { get; init; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CorrelationId { get; init; }

    public int Attempt { get; init; } = 1;

    public required Guid ClientOrgId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ClientSSId { get; init; }

    public required Guid ServerOrgId { get; init; }

    public string Endpoint { get; init; } = string.Empty;

    public bool UnknownEndpoint { get; init; }

    /// <summary>Caminho chamado, sem query string.</summary>
    public required string Path { get; init; }

    public string ApiVersion { get; init; } = string.Empty;

    public string Family { get; init; } = string.Empty;

    public string FrequencyClass { get; init; } = string.Empty;

    public required string HttpMethod { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EndpointUriPrefix { get; init; }

    /// <summary>De 200 a 599, ou nulo quando não houve status (o <see cref="Outcome"/> diz por quê).</summary>
    public int? StatusCode { get; init; }

    public required string Outcome { get; init; }

    public string StatusOrigin { get; init; } = OrigensDoStatus.Counterparty;

    public required DateTimeOffset Timestamp { get; init; }

    public required long ProcessTimespan { get; init; }

    public long? TimeToFirstByte { get; init; }

    public long ResponseBytes { get; init; }

    public JsonElement AdditionalInfo { get; init; } = ObjetoVazio.Valor;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DocumentHash { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AccountHash { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HmacKeyVersion { get; init; }

    [JsonIgnore]
    public override string? ChaveDeOrdem => CorrelationId;
}

/// <summary>O objeto JSON vazio, para <c>additionalInfo</c>.</summary>
internal static class ObjetoVazio
{
    public static JsonElement Valor { get; } = JsonDocument.Parse("{}").RootElement.Clone();
}
