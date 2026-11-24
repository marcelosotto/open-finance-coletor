using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenFinance.Coletor.Contrato.Eventos;

/// <summary>
/// <c>resposta.capturada</c>: uma resposta que passou no filtro do MQD, com o corpo inteiro, para o
/// Validador MQD (RN60, RN74).
/// </summary>
public sealed record RespostaCapturada : Evento
{
    /// <summary>Motivo de um corpo não enviado.</summary>
    public const string CorpoGrandeDemais = "corpo_grande_demais";

    public override string EventType => TiposDeEvento.RespostaCapturada;

    public required string Role { get; init; }

    public required Guid FapiInteractionId { get; init; }

    public string ReceivedFapiInteractionId { get; init; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CorrelationId { get; init; }

    public required Guid ClientOrgId { get; init; }

    public required Guid ServerOrgId { get; init; }

    public string Endpoint { get; init; } = string.Empty;

    public string ApiVersion { get; init; } = string.Empty;

    public string Family { get; init; } = string.Empty;

    public string FrequencyClass { get; init; } = string.Empty;

    public required string HttpMethod { get; init; }

    public int? StatusCode { get; init; }

    public required DateTimeOffset Timestamp { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DocumentHash { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AccountHash { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HmacKeyVersion { get; init; }

    /// <summary>Query string da requisição, vazia se não houver.</summary>
    public string Query { get; init; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ConsentId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResourceId { get; init; }

    public int Page { get; init; } = 1;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Body { get; init; }

    public long BodyBytes { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BodySkipReason { get; init; }

    [JsonIgnore]
    public override string? ChaveDeOrdem => CorrelationId;

    /// <summary>
    /// Põe o corpo no evento. Até o <paramref name="teto"/>, o corpo vai inteiro, sem truncar. Acima
    /// dele, o evento sai sem <c>body</c>, com <c>bodySkipReason</c> e o tamanho real (RN74).
    /// </summary>
    public RespostaCapturada ComCorpo(ReadOnlySpan<byte> corpoJson, long teto)
    {
        if (corpoJson.Length > teto)
        {
            return this with { Body = null, BodyBytes = corpoJson.Length, BodySkipReason = CorpoGrandeDemais };
        }

        var leitor = new Utf8JsonReader(corpoJson);
        using var documento = JsonDocument.ParseValue(ref leitor);
        return this with { Body = documento.RootElement.Clone(), BodyBytes = corpoJson.Length, BodySkipReason = null };
    }
}
