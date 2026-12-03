using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Coleta.Saude;

/// <summary>O sinal de vida que uma instância grava a cada 30 s (RN80, FR-001).</summary>
public sealed record SinalDeVida(string Instancia, string Host, IReadOnlyList<string> Papeis, DateTimeOffset IniciadaEm, DateTimeOffset Em, DateTimeOffset? UltimoCicloEm);

/// <summary>As instâncias e o sinal de vida (FR-001 a FR-003).</summary>
public interface IInstancias
{
    Task GravarSinalAsync(SinalDeVida sinal, CancellationToken cancellationToken);

    Task MarcarParadaAsync(string instancia, DateTimeOffset em, CancellationToken cancellationToken);

    Task<IReadOnlyList<Instancia>> ListarAsync(CancellationToken cancellationToken);
}

/// <summary>As contagens por minuto, somadas entre as instâncias (FR-004, research R1).</summary>
public interface IContagensDaSaude
{
    /// <summary>A soma de cada chave nos minutos de <paramref name="de"/> (incluído) a <paramref name="ate"/> (excluído).</summary>
    Task<ContagensSomadas> SomarAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>As contagens de um minuto ou de uma hora, pelo início.</summary>
public sealed record ContagemDoPeriodo(DateTimeOffset Inicio, ContagensSomadas Contagens);

/// <summary>
/// As contagens dos desfechos para o zoom dos erros (RN95): minuto a minuto nas últimas 2 h e hora a hora nas últimas
/// 49 h. Só a chave <see cref="ChavesDaSaude.Desfechos"/> vai para as horas.
/// </summary>
public interface IContagensDosErros
{
    /// <summary>Os minutos de <paramref name="de"/> (incluído) a <paramref name="ate"/> (excluído), do mais velho para o mais novo.</summary>
    Task<IReadOnlyList<ContagemDoPeriodo>> PorMinutoAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>As horas de <paramref name="de"/> (incluída) a <paramref name="ate"/> (excluída), da mais velha para a mais nova.</summary>
    Task<IReadOnlyList<ContagemDoPeriodo>> PorHoraAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>Os fluxos de uma transmissora para a saúde: vencidos na fila, o mais antigo, quarentena, bloqueados e o total.</summary>
public sealed record FluxosDaTransmissora(string OrganisationId, long Vencidos, DateTimeOffset? MaisAntigoEm, long EmQuarentena, long Bloqueados, long Total);

/// <summary>O buffer durável da coleta: quantos eventos e a hora do mais antigo.</summary>
public sealed record EstadoDoBuffer(long Tamanho, DateTimeOffset? MaisAntigoEm)
{
    public TimeSpan? Idade(DateTimeOffset agora) => MaisAntigoEm is { } mais ? (agora > mais ? agora - mais : TimeSpan.Zero) : null;
}

/// <summary>O que a saúde lê do MongoDB (FR-006, FR-010).</summary>
public interface ILeituraDaSaude
{
    Task<IReadOnlyList<FluxosDaTransmissora>> FluxosPorTransmissoraAsync(DateTimeOffset agora, CancellationToken cancellationToken);

    Task<EstadoDoBuffer> BufferAsync(CancellationToken cancellationToken);

    /// <summary>O nome de cada transmissora cadastrada, pelo <c>organisationId</c>.</summary>
    Task<IReadOnlyDictionary<string, string>> NomesDasTransmissorasAsync(CancellationToken cancellationToken);
}

/// <summary>Uma transmissora na foto do minuto.</summary>
public sealed record FotoDaTransmissora(string OrganisationId, long Vencidos, DateTimeOffset? MaisAntigoEm, long Coletas);

/// <summary>A foto de um minuto (RN83, FR-012).</summary>
public sealed record FotoDeSaude(DateTimeOffset Em, IReadOnlyList<FotoDaTransmissora> Transmissoras, long BufferTamanho, long BufferIdadeSegundos, long BufferDescartes);

/// <summary>As fotos e a trava do minuto (FR-011 a FR-013).</summary>
public interface IFotosDeSaude
{
    /// <summary>Tenta a trava do minuto; só quem ganha grava a foto.</summary>
    Task<bool> PegarMinutoAsync(DateTimeOffset minuto, string dono, CancellationToken cancellationToken);

    Task GravarAsync(FotoDeSaude foto, CancellationToken cancellationToken);

    /// <summary>As fotos de <paramref name="de"/> (incluído) a <paramref name="ate"/> (excluído), da mais velha para a mais nova.</summary>
    Task<IReadOnlyList<FotoDeSaude>> LerAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>Um alerta gravado (RN89).</summary>
public sealed record Alerta(
    string AlertaId,
    string Tipo,
    string Nivel,
    string Estado,
    string? Transmissora,
    string Detalhe,
    DateTimeOffset AbertoEm,
    DateTimeOffset? ResolvidoEm);

/// <summary>Os alertas que a rodada abriu e resolveu.</summary>
public sealed record MudancasDeAlertas(IReadOnlyList<Alerta> Abertos, IReadOnlyList<Alerta> Resolvidos);

/// <summary>Os alertas do Coletor (FR-014 a FR-016).</summary>
public interface IAlertas
{
    /// <summary>Abre os desejados que não estão abertos e resolve os abertos que saíram da lista.</summary>
    Task<MudancasDeAlertas> AplicarAsync(IReadOnlyList<AlertaDesejado> desejados, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Os alertas, do mais novo para o mais antigo, filtrados por estado e nível quando dados.</summary>
    Task<IReadOnlyList<Alerta>> ListarAsync(string? estado, string? nivel, int teto, CancellationToken cancellationToken);
}
