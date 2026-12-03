using OpenFinance.Coletor.Dominio.Coleta;

namespace OpenFinance.Coletor.Coleta.Saude;

/// <summary>Um grupo de coletas da tabela de execuções: transmissora, família, fluxo, endpoint, desfecho e código.</summary>
public sealed record ChaveDoDesfecho(string Transmissora, string Familia, string Fluxo, string? Endpoint, string Desfecho, string? Codigo);

/// <summary>As coletas de um grupo na janela e a última delas.</summary>
public sealed record GrupoDeExecucoes(ChaveDoDesfecho Chave, long Quantidade, DateTimeOffset UltimaEm);

/// <summary>Uma hora da evolução: as coletas do endpoint, as que contam falha e as ocorrências do erro.</summary>
public sealed record HoraDosErros(DateTimeOffset Hora, long Coletas, long ComFalha, long Ocorrencias);

/// <summary>As horas com coleta da evolução e a última ocorrência do erro na janela.</summary>
public sealed record SerieDosErros(IReadOnlyList<HoraDosErros> Horas, DateTimeOffset? UltimaEm);

/// <summary>Os filtros da evolução: todos opcionais e por igualdade.</summary>
public sealed record FiltroDosErros(
    string? Transmissora = null, string? Familia = null, string? Fluxo = null, string? Endpoint = null, string? Desfecho = null, string? Codigo = null);

/// <summary>
/// A tabela de execuções da base de transações (ADR-012): ligada pela mesma configuração da base (RN47). Desligada, as
/// leituras não acontecem, e a API responde que o dado não está disponível neste ambiente.
/// </summary>
public interface ILeituraDasExecucoes
{
    bool Ligada { get; }

    /// <summary>As coletas de <paramref name="de"/> (incluído) a <paramref name="ate"/> (excluído) por grupo.</summary>
    Task<IReadOnlyList<GrupoDeExecucoes>> AgruparAsync(string? transmissora, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>As horas com coleta, da mais velha para a mais nova, pelos filtros.</summary>
    Task<SerieDosErros> SerieAsync(FiltroDosErros filtro, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>A coleta sem sucesso mais recente do fluxo, com a chamada; nula sem nenhuma.</summary>
    Task<UltimaFalha?> UltimaFalhaAsync(ChaveDoFluxo fluxo, CancellationToken cancellationToken);
}

/// <summary>O fluxo na tabela de execuções: a chave de ordenação e o id.</summary>
public sealed record ChaveDoFluxo(string FluxoId, string Transmissora, string Familia, string Fluxo);

/// <summary>Os fluxos que estão agora com um último desfecho sem sucesso, contados por transmissora, família, fluxo, desfecho e código.</summary>
public sealed record FluxosComFalha(string Transmissora, string Familia, string Fluxo, string Desfecho, string? Codigo, long Quantidade);

/// <summary>A contagem, na hora, dos fluxos pelo último desfecho sem sucesso (RN95). É estado do fluxo, no MongoDB.</summary>
public interface IFluxosComFalha
{
    Task<IReadOnlyList<FluxosComFalha>> ContarAsync(string? transmissora, CancellationToken cancellationToken);
}

public sealed record TotaisDosErros(long Coletas, long ComFalha, long SemSucesso)
{
    public double TaxaDeErro => Coletas == 0 ? 0 : (double)ComFalha / Coletas;
}

public sealed record ItemDosErros(
    ChaveDoDesfecho Chave,
    string Nome,
    bool ContaFalha,
    long Ocorrencias,
    long ColetasDoEndpoint,
    long FluxosAfetados,
    DateTimeOffset UltimaEm,
    bool AindaAcontecendo,
    Explicacao Explicacao);

public sealed record ResumoDosErros(DateTimeOffset AtualizadoEm, DateTimeOffset De, DateTimeOffset Ate, int Horas, TotaisDosErros Totais, IReadOnlyList<ItemDosErros> Itens);

public sealed record EvolucaoDosErros(
    DateTimeOffset De, DateTimeOffset Ate, int Horas, IReadOnlyList<HoraDosErros> Itens, DateTimeOffset? InicioDoProblema, bool ComecouAntesDaJanela, DateTimeOffset? UltimaEm, bool AindaAcontecendo);

/// <summary>
/// O zoom dos erros da coleta (RN95): as coletas sem sucesso de uma janela por transmissora, endpoint, desfecho e código,
/// em ordem de impacto, e a evolução por hora de um erro, com o começo do problema. Lê a tabela de execuções da base
/// de transações no ClickHouse (ADR-012) e o estado dos fluxos no MongoDB.
/// </summary>
public sealed class PainelDeErros(ILeituraDasExecucoes execucoes, IFluxosComFalha fluxos, ILeituraDaSaude leitura, TimeProvider relogio)
{
    public const int HorasMaximas = 48;

    /// <summary>Uma ocorrência nos últimos 10 minutos quer dizer que o erro ainda está acontecendo.</summary>
    public static readonly TimeSpan AindaAcontecendo = TimeSpan.FromMinutes(10);

    public bool Ligada => execucoes.Ligada;

    public static string? ValidarHoras(int horas) => horas is >= 1 and <= HorasMaximas ? null : $"use de 1 a {HorasMaximas} horas.";

    public async Task<ResumoDosErros> ResumirAsync(string? transmissora, int horas, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var (de, ate) = Janela(agora, horas);
        var grupos = await execucoes.AgruparAsync(transmissora, de, ate, cancellationToken).ConfigureAwait(false);
        var afetados = await fluxos.ContarAsync(transmissora, cancellationToken).ConfigureAwait(false);
        var nomes = await leitura.NomesDasTransmissorasAsync(cancellationToken).ConfigureAwait(false);
        return Montar(agora, de, ate, horas, grupos, afetados, nomes);
    }

    public async Task<EvolucaoDosErros> EvolucaoAsync(FiltroDosErros filtro, int horas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var agora = relogio.GetUtcNow();
        var de = Hora(agora).AddHours(-(horas - 1));
        var serie = await execucoes.SerieAsync(filtro, de, agora, cancellationToken).ConfigureAwait(false);
        return MontarEvolucao(agora, de, horas, serie);
    }

    /// <summary>Com 1 hora, os últimos 60 minutos, como a saúde; com mais, as horas cheias e a hora corrente.</summary>
    public static (DateTimeOffset De, DateTimeOffset Ate) Janela(DateTimeOffset agora, int horas) =>
        horas == 1 ? (agora.AddHours(-1), agora) : (Hora(agora).AddHours(-(horas - 1)), agora);

    /// <summary>O resumo a partir dos grupos já lidos (o cálculo puro, para os testes).</summary>
    public static ResumoDosErros Montar(
        DateTimeOffset agora,
        DateTimeOffset de,
        DateTimeOffset ate,
        int horas,
        IReadOnlyList<GrupoDeExecucoes> grupos,
        IReadOnlyList<FluxosComFalha> afetados,
        IReadOnlyDictionary<string, string> nomes)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(afetados);
        ArgumentNullException.ThrowIfNull(nomes);
        var porEndpoint = grupos
            .GroupBy(g => (g.Chave.Transmissora, g.Chave.Familia, g.Chave.Fluxo, g.Chave.Endpoint))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantidade));
        var porFluxo = afetados.ToDictionary(a => (a.Transmissora, a.Familia, a.Fluxo, a.Desfecho, a.Codigo), a => a.Quantidade);
        var itens = grupos
            .Where(g => g.Chave.Desfecho != DesfechoDaColeta.Sucesso && g.Quantidade > 0)
            .Select(g => new ItemDosErros(
                g.Chave,
                nomes.TryGetValue(g.Chave.Transmissora, out var nome) ? nome : g.Chave.Transmissora,
                PoliticaDeDesfecho.ContaFalha(g.Chave.Desfecho),
                g.Quantidade,
                porEndpoint[(g.Chave.Transmissora, g.Chave.Familia, g.Chave.Fluxo, g.Chave.Endpoint)],
                porFluxo.GetValueOrDefault((g.Chave.Transmissora, g.Chave.Familia, g.Chave.Fluxo, g.Chave.Desfecho, g.Chave.Codigo)),
                g.UltimaEm,
                agora - g.UltimaEm <= AindaAcontecendo,
                ExplicacaoDoErro.Para(g.Chave.Desfecho, g.Chave.Codigo)))
            .OrderByDescending(i => i.Ocorrencias)
            .ThenBy(i => i.Chave.Transmissora, StringComparer.Ordinal)
            .ThenBy(i => i.Chave.Endpoint, StringComparer.Ordinal)
            .ThenBy(i => i.Chave.Codigo, StringComparer.Ordinal)
            .ToList();
        var totais = new TotaisDosErros(
            grupos.Sum(g => g.Quantidade),
            grupos.Where(g => PoliticaDeDesfecho.ContaFalha(g.Chave.Desfecho)).Sum(g => g.Quantidade),
            grupos.Where(g => g.Chave.Desfecho != DesfechoDaColeta.Sucesso).Sum(g => g.Quantidade));
        return new ResumoDosErros(agora, de, ate, horas, totais, itens);
    }

    /// <summary>A evolução a partir da série já lida (o cálculo puro, para os testes): as horas sem coleta vêm com zero.</summary>
    public static EvolucaoDosErros MontarEvolucao(DateTimeOffset agora, DateTimeOffset de, int horas, SerieDosErros serie)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var porHora = serie.Horas.ToDictionary(h => h.Hora);
        var itens = Enumerable.Range(0, horas).Select(i => de.AddHours(i)).Select(h => porHora.GetValueOrDefault(h) ?? new HoraDosErros(h, 0, 0, 0)).ToList();
        DateTimeOffset? inicio = null;
        var comecouAntes = false;
        var ultimaHora = itens.FindLastIndex(h => h.Ocorrencias > 0);
        if (ultimaHora >= 0)
        {
            var primeira = ultimaHora;
            while (primeira > 0 && itens[primeira - 1].Ocorrencias > 0)
            {
                primeira--;
            }

            inicio = itens[primeira].Hora;
            comecouAntes = primeira == 0;
        }

        return new EvolucaoDosErros(de, agora, horas, itens, inicio, comecouAntes, serie.UltimaEm, serie.UltimaEm is { } u && agora - u <= AindaAcontecendo);
    }

    public static DateTimeOffset Hora(DateTimeOffset em) => new(em.UtcTicks - (em.UtcTicks % TimeSpan.TicksPerHour), TimeSpan.Zero);
}
