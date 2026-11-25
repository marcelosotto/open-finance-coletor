namespace OpenFinance.Coletor.Dominio.Fluxos;

/// <summary>Os estados de um fluxo (data-model).</summary>
public static class EstadosDoFluxo
{
    public const string Ativo = "ativo";
    public const string Desligado = "desligado";
    public const string Bloqueado = "bloqueado";
    public const string EmQuarentena = "em_quarentena";
}

/// <summary>Os motivos gravados com o estado do fluxo.</summary>
public static class MotivosDoFluxo
{
    public const string ConsentimentoRevogado = "consentimento_revogado";
    public const string ConsentimentoVencido = "consentimento_vencido";
    public const string FluxoDesligado = "fluxo_desligado";
    public const string NaoAutorizado = "nao_autorizado";
    public const string RecursoIndisponivel = "recurso_indisponivel";
    public const string FalhasSeguidas = "falhas_seguidas";
}

/// <summary>
/// Um fluxo que deve existir: um recurso × um fluxo da configuração, ou o fluxo <c>recursos</c> do consentimento
/// (FR-010, FR-011, FR-014).
/// </summary>
public sealed record FluxoDesejado
{
    public required string Transmissora { get; init; }

    public required string ConsentId { get; init; }

    public required string Familia { get; init; }

    public required string ResourceId { get; init; }

    public required string Fluxo { get; init; }

    public required string Estado { get; init; }

    public required bool ConsentimentoAutorizado { get; init; }

    public DateTimeOffset? ExpiraEm { get; init; }

    public required bool RecursoDisponivel { get; init; }

    public string? StatusDoRecurso { get; init; }

    public required string Periodicidade { get; init; }

    /// <summary><c>transmissora:familia:resourceId:fluxo</c>: o fluxo é único por recurso e fluxo (FR-014).</summary>
    public string Id => $"{Transmissora}:{Familia}:{ResourceId}:{Fluxo}";
}
