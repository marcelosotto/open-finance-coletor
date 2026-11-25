namespace OpenFinance.Coletor.Dominio.Consentimentos;

/// <summary>Os dois jeitos de conferir (FR-005).</summary>
public enum TipoDeConferencia
{
    Nenhuma,

    /// <summary>Só o que mudou, com <c>atualizadoDesde</c>.</summary>
    Mudancas,

    /// <summary>A lista inteira, sem filtro.</summary>
    Inteira,
}

/// <summary>A decisão da agenda: o que rodar, por quê e com que <c>atualizadoDesde</c>.</summary>
public sealed record DecisaoDaConferencia(TipoDeConferencia Tipo, string? Motivo, DateTimeOffset? AtualizadoDesde)
{
    public static readonly DecisaoDaConferencia Nada = new(TipoDeConferencia.Nenhuma, null, null);
}

/// <summary>As regras de tempo da conferência (RN18a, research R8).</summary>
public sealed record RegrasDaConferencia
{
    /// <summary>Entre uma conferência do que mudou e a seguinte. Padrão: 1 hora.</summary>
    public TimeSpan Intervalo { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Subtraída do início da última conferência com sucesso. Padrão: 10 minutos.</summary>
    public TimeSpan Folga { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>A hora local da lista inteira diária. Padrão: 03:00.</summary>
    public TimeOnly HorarioDaInteira { get; init; } = new(3, 0);

    /// <summary>O fuso da hora local. Padrão: -03:00, o de Brasília, sem horário de verão.</summary>
    public TimeSpan Fuso { get; init; } = TimeSpan.FromHours(-3);

    /// <summary>Com <c>true</c>, a rodada de hora em hora lê a lista inteira, para uma fonte sem <c>atualizadoDesde</c>.</summary>
    public bool SemFiltro { get; init; }
}

/// <summary>O que a agenda sabe das rodadas anteriores.</summary>
public sealed record SituacaoDaConferencia
{
    public bool BaseVazia { get; init; }

    public bool PedidoDeListaInteira { get; init; }

    /// <summary>O início da última rodada com sucesso, de qualquer tipo.</summary>
    public DateTimeOffset? UltimaComSucesso { get; init; }

    /// <summary>O início da última lista inteira com sucesso.</summary>
    public DateTimeOffset? UltimaInteiraComSucesso { get; init; }
}

/// <summary>Decide o que a conferência roda agora (FR-005, FR-007).</summary>
public static class AgendaDaConferencia
{
    public const string MotivoBaseVazia = "base_vazia";
    public const string MotivoTrocaDaChave = "troca_da_chave";
    public const string MotivoDiaria = "diaria";
    public const string MotivoAgenda = "agenda";

    public static DecisaoDaConferencia Decidir(DateTimeOffset agora, SituacaoDaConferencia situacao, RegrasDaConferencia regras)
    {
        ArgumentNullException.ThrowIfNull(situacao);
        ArgumentNullException.ThrowIfNull(regras);
        if (situacao.BaseVazia)
        {
            return Inteira(MotivoBaseVazia);
        }

        if (situacao.PedidoDeListaInteira)
        {
            return Inteira(MotivoTrocaDaChave);
        }

        var marcoDeHoje = MarcoDaInteira(agora, regras);
        if (agora >= marcoDeHoje && (situacao.UltimaInteiraComSucesso is not { } inteira || inteira < marcoDeHoje))
        {
            return Inteira(MotivoDiaria);
        }

        if (situacao.UltimaComSucesso is not { } ultima)
        {
            return Inteira(MotivoAgenda);
        }

        if (agora - ultima < regras.Intervalo)
        {
            return DecisaoDaConferencia.Nada;
        }

        return regras.SemFiltro
            ? Inteira(MotivoAgenda)
            : new DecisaoDaConferencia(TipoDeConferencia.Mudancas, MotivoAgenda, ultima - regras.Folga);
    }

    /// <summary>O instante de hoje, na hora local, em que a lista inteira diária fica devida.</summary>
    public static DateTimeOffset MarcoDaInteira(DateTimeOffset agora, RegrasDaConferencia regras)
    {
        ArgumentNullException.ThrowIfNull(regras);
        var local = agora.ToOffset(regras.Fuso);
        return new DateTimeOffset(DateOnly.FromDateTime(local.DateTime), regras.HorarioDaInteira, regras.Fuso);
    }

    private static DecisaoDaConferencia Inteira(string motivo) => new(TipoDeConferencia.Inteira, motivo, null);
}
