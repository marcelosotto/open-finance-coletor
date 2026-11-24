using System.Text.Json.Serialization;

namespace OpenFinance.Coletor.Contrato.Eventos;

/// <summary>
/// <c>paginacao.concluida</c>: o resumo de uma paginação completa da coleta ativa, para o Validador
/// MQD (RN46). Sai depois da última página (RN65).
/// </summary>
public sealed record PaginacaoConcluida : Evento
{
    public override string EventType => TiposDeEvento.PaginacaoConcluida;

    public required string CorrelationId { get; init; }

    /// <summary>Sempre <c>CLIENT</c>: só a coleta ativa pagina por conta própria.</summary>
    public string Role { get; init; } = Papeis.Client;

    public required Guid ServerOrgId { get; init; }

    public string Endpoint { get; init; } = string.Empty;

    public string ApiVersion { get; init; } = string.Empty;

    public string Family { get; init; } = string.Empty;

    public required Guid FirstFapiInteractionId { get; init; }

    public required IReadOnlyList<PaginaDaConsulta> Pages { get; init; }

    [JsonIgnore]
    public override string? ChaveDeOrdem => CorrelationId;
}

/// <summary>Uma página de uma paginação.</summary>
public sealed record PaginaDaConsulta
{
    public required int Page { get; init; }

    public required Guid FapiInteractionId { get; init; }

    public int Records { get; init; }

    public int? TotalRecordsDeclared { get; init; }

    public int? TotalPagesDeclared { get; init; }

    public IReadOnlyList<string> RecordIds { get; init; } = [];
}
