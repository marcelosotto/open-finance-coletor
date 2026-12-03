using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Coleta.Saude;

/// <summary>A chave de uma contagem de desfechos (<see cref="ChavesDaSaude.Desfechos"/>), lida de volta.</summary>
public sealed record ChaveDoDesfecho(string Transmissora, string Familia, string Fluxo, string? Endpoint, string Desfecho, string? Codigo)
{
    /// <summary>As contagens de desfechos de um período, pela chave; as outras chaves ficam de fora.</summary>
    public static IEnumerable<(ChaveDoDesfecho Chave, long Valor)> Ler(ContagensSomadas contagens)
    {
        ArgumentNullException.ThrowIfNull(contagens);
        foreach (var (resto, valor) in contagens.PorPrefixo(ChavesDaSaude.Desfechos))
        {
            var partes = resto.Split(ChavesDaSaude.Separador);
            if (partes.Length == 6)
            {
                yield return (new ChaveDoDesfecho(partes[0], partes[1], partes[2], Nulo(partes[3]), partes[4], Nulo(partes[5])), valor);
            }
        }
    }

    private static string? Nulo(string valor) => valor == "-" ? null : valor;
}

/// <summary>Os fluxos que estão agora com um último desfecho sem sucesso, contados por transmissora, família, fluxo, desfecho e código.</summary>
public sealed record FluxosComFalha(string Transmissora, string Familia, string Fluxo, string Desfecho, string? Codigo, long Quantidade);

/// <summary>A contagem, na hora, dos fluxos pelo último desfecho sem sucesso (RN95).</summary>
public interface IFluxosComFalha
{
    Task<IReadOnlyList<FluxosComFalha>> ContarAsync(string? transmissora, CancellationToken cancellationToken);
}

/// <summary>Os filtros da evolução: todos opcionais e por igualdade.</summary>
public sealed record FiltroDosErros(
    string? Transmissora = null, string? Familia = null, string? Fluxo = null, string? Endpoint = null, string? Desfecho = null, string? Codigo = null)
{
    /// <summary>Se a chave é do mesmo endpoint dos filtros, sem olhar desfecho e código.</summary>
    public bool DoEndpoint(ChaveDoDesfecho chave) =>
        Igual(Transmissora, chave.Transmissora) && Igual(Familia, chave.Familia) && Igual(Fluxo, chave.Fluxo) && Igual(Endpoint, chave.Endpoint);

    /// <summary>Se a chave é uma ocorrência do erro: o endpoint, e o desfecho e o código pedidos (sem eles, qualquer não sucesso).</summary>
    public bool DoErro(ChaveDoDesfecho chave) =>
        DoEndpoint(chave)
        && chave.Desfecho != DesfechoDaColeta.Sucesso
        && Igual(Desfecho, chave.Desfecho)
        && Igual(Codigo, chave.Codigo);

    private static bool Igual(string? filtro, string? valor) => filtro is not { Length: > 0 } || string.Equals(filtro, valor, StringComparison.Ordinal);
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
    DateTimeOffset? UltimaEm,
    bool AindaAcontecendo,
    Explicacao Explicacao);

public sealed record ResumoDosErros(DateTimeOffset AtualizadoEm, DateTimeOffset De, DateTimeOffset Ate, int Horas, TotaisDosErros Totais, IReadOnlyList<ItemDosErros> Itens);

public sealed record HoraDosErros(DateTimeOffset Hora, long Coletas, long ComFalha, long Ocorrencias);

public sealed record EvolucaoDosErros(
    DateTimeOffset De, DateTimeOffset Ate, int Horas, IReadOnlyList<HoraDosErros> Itens, DateTimeOffset? InicioDoProblema, bool ComecouAntesDaJanela, DateTimeOffset? UltimaEm, bool AindaAcontecendo);

/// <summary>
/// O zoom dos erros da coleta (RN95): as coletas sem sucesso de uma janela por transmissora, endpoint, desfecho e código,
/// em ordem de impacto, e a evolução por hora de um erro, com o começo do problema.
/// </summary>
public sealed class PainelDeErros(IContagensDosErros contagens, IFluxosComFalha fluxos, ILeituraDaSaude leitura, TimeProvider relogio)
{
    public const int HorasMaximas = 48;

    /// <summary>Uma ocorrência nos últimos 10 minutos quer dizer que o erro ainda está acontecendo.</summary>
    public static readonly TimeSpan AindaAcontecendo = TimeSpan.FromMinutes(10);

    /// <summary>A última ocorrência é procurada minuto a minuto nas 2 h que os minutos ficam no Redis.</summary>
    public static readonly TimeSpan JanelaDosMinutos = TimeSpan.FromHours(2);

    public static string? ValidarHoras(int horas) => horas is >= 1 and <= HorasMaximas ? null : $"use de 1 a {HorasMaximas} horas.";

    public async Task<ResumoDosErros> ResumirAsync(string? transmissora, int horas, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var (de, ate, periodos) = await JanelaAsync(agora, horas, cancellationToken).ConfigureAwait(false);
        var minutos = await contagens.PorMinutoAsync(agora - JanelaDosMinutos, agora, cancellationToken).ConfigureAwait(false);
        var afetados = await fluxos.ContarAsync(transmissora, cancellationToken).ConfigureAwait(false);
        var nomes = await leitura.NomesDasTransmissorasAsync(cancellationToken).ConfigureAwait(false);
        return Montar(agora, de, ate, horas, periodos, minutos, afetados, nomes, transmissora);
    }

    public async Task<EvolucaoDosErros> EvolucaoAsync(FiltroDosErros filtro, int horas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var agora = relogio.GetUtcNow();
        var de = Hora(agora).AddHours(-(horas - 1));
        var periodos = await contagens.PorHoraAsync(de, agora, cancellationToken).ConfigureAwait(false);
        var minutos = await contagens.PorMinutoAsync(agora - JanelaDosMinutos, agora, cancellationToken).ConfigureAwait(false);
        return MontarEvolucao(agora, de, horas, periodos, minutos, filtro);
    }

    /// <summary>O resumo a partir das contagens já lidas (o cálculo puro, para os testes).</summary>
    public static ResumoDosErros Montar(
        DateTimeOffset agora,
        DateTimeOffset de,
        DateTimeOffset ate,
        int horas,
        IReadOnlyList<ContagemDoPeriodo> periodos,
        IReadOnlyList<ContagemDoPeriodo> minutos,
        IReadOnlyList<FluxosComFalha> afetados,
        IReadOnlyDictionary<string, string> nomes,
        string? transmissora)
    {
        ArgumentNullException.ThrowIfNull(periodos);
        ArgumentNullException.ThrowIfNull(minutos);
        ArgumentNullException.ThrowIfNull(afetados);
        ArgumentNullException.ThrowIfNull(nomes);
        var filtro = new FiltroDosErros(transmissora);
        var porChave = periodos
            .SelectMany(p => ChaveDoDesfecho.Ler(p.Contagens))
            .Where(c => filtro.DoEndpoint(c.Chave))
            .GroupBy(c => c.Chave)
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Valor));
        var ultimas = UltimasOcorrencias(minutos, filtro);
        var porEndpoint = porChave
            .GroupBy(s => (s.Key.Transmissora, s.Key.Familia, s.Key.Fluxo, s.Key.Endpoint))
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Value));
        var porFluxo = afetados.ToDictionary(a => (a.Transmissora, a.Familia, a.Fluxo, a.Desfecho, a.Codigo), a => a.Quantidade);
        var itens = porChave
            .Where(s => s.Key.Desfecho != DesfechoDaColeta.Sucesso && s.Value > 0)
            .Select(s =>
            {
                var ultima = ultimas.TryGetValue(s.Key, out var em) ? em : (DateTimeOffset?)null;
                return new ItemDosErros(
                    s.Key,
                    nomes.TryGetValue(s.Key.Transmissora, out var nome) ? nome : s.Key.Transmissora,
                    PoliticaDeDesfecho.ContaFalha(s.Key.Desfecho),
                    s.Value,
                    porEndpoint[(s.Key.Transmissora, s.Key.Familia, s.Key.Fluxo, s.Key.Endpoint)],
                    porFluxo.GetValueOrDefault((s.Key.Transmissora, s.Key.Familia, s.Key.Fluxo, s.Key.Desfecho, s.Key.Codigo)),
                    ultima,
                    ultima is { } u && agora - u <= AindaAcontecendo,
                    ExplicacaoDoErro.Para(s.Key.Desfecho, s.Key.Codigo));
            })
            .OrderByDescending(i => i.Ocorrencias)
            .ThenBy(i => i.Chave.Transmissora, StringComparer.Ordinal)
            .ThenBy(i => i.Chave.Endpoint, StringComparer.Ordinal)
            .ThenBy(i => i.Chave.Codigo, StringComparer.Ordinal)
            .ToList();
        var totais = new TotaisDosErros(
            porChave.Values.Sum(),
            porChave.Where(s => PoliticaDeDesfecho.ContaFalha(s.Key.Desfecho)).Sum(s => s.Value),
            porChave.Where(s => s.Key.Desfecho != DesfechoDaColeta.Sucesso).Sum(s => s.Value));
        return new ResumoDosErros(agora, de, ate, horas, totais, itens);
    }

    /// <summary>A evolução a partir das contagens já lidas (o cálculo puro, para os testes).</summary>
    public static EvolucaoDosErros MontarEvolucao(
        DateTimeOffset agora, DateTimeOffset de, int horas, IReadOnlyList<ContagemDoPeriodo> periodos, IReadOnlyList<ContagemDoPeriodo> minutos, FiltroDosErros filtro)
    {
        ArgumentNullException.ThrowIfNull(periodos);
        ArgumentNullException.ThrowIfNull(filtro);
        var porHora = periodos.ToDictionary(p => p.Inicio, p => ChaveDoDesfecho.Ler(p.Contagens).ToList());
        var itens = new List<HoraDosErros>(horas);
        for (var i = 0; i < horas; i++)
        {
            var hora = de.AddHours(i);
            var chaves = porHora.GetValueOrDefault(hora) ?? [];
            itens.Add(new HoraDosErros(
                hora,
                chaves.Where(c => filtro.DoEndpoint(c.Chave)).Sum(c => c.Valor),
                chaves.Where(c => filtro.DoEndpoint(c.Chave) && PoliticaDeDesfecho.ContaFalha(c.Chave.Desfecho)).Sum(c => c.Valor),
                chaves.Where(c => filtro.DoErro(c.Chave)).Sum(c => c.Valor)));
        }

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

        var ultimas = UltimasOcorrencias(minutos ?? [], filtro);
        DateTimeOffset? ultimaEm = ultimas.Count == 0 ? null : ultimas.Values.Max();
        return new EvolucaoDosErros(de, agora, horas, itens, inicio, comecouAntes, ultimaEm, ultimaEm is { } u && agora - u <= AindaAcontecendo);
    }

    public static DateTimeOffset Hora(DateTimeOffset em) => new(em.UtcTicks - (em.UtcTicks % TimeSpan.TicksPerHour), TimeSpan.Zero);

    private static Dictionary<ChaveDoDesfecho, DateTimeOffset> UltimasOcorrencias(IReadOnlyList<ContagemDoPeriodo> minutos, FiltroDosErros filtro)
    {
        var ultimas = new Dictionary<ChaveDoDesfecho, DateTimeOffset>();
        foreach (var minuto in minutos)
        {
            foreach (var (chave, valor) in ChaveDoDesfecho.Ler(minuto.Contagens))
            {
                if (valor > 0 && filtro.DoErro(chave) && (!ultimas.TryGetValue(chave, out var em) || minuto.Inicio > em))
                {
                    ultimas[chave] = minuto.Inicio;
                }
            }
        }

        return ultimas;
    }

    /// <summary>Com 1 hora, os mesmos 60 minutos da saúde (os 59 cheios e o corrente); com mais, as horas cheias e a hora corrente.</summary>
    private async Task<(DateTimeOffset De, DateTimeOffset Ate, IReadOnlyList<ContagemDoPeriodo> Periodos)> JanelaAsync(
        DateTimeOffset agora, int horas, CancellationToken cancellationToken)
    {
        if (horas == 1)
        {
            var ate = JanelaDaSerie.Minuto(agora).AddMinutes(1);
            var de = ate.AddMinutes(-60);
            return (de, ate, await contagens.PorMinutoAsync(de, ate, cancellationToken).ConfigureAwait(false));
        }

        var inicio = Hora(agora).AddHours(-(horas - 1));
        return (inicio, agora, await contagens.PorHoraAsync(inicio, agora, cancellationToken).ConfigureAwait(false));
    }
}
