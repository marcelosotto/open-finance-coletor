using System.Globalization;

namespace OpenFinance.Coletor.Dominio.Saude;

/// <summary>A cor do semáforo e de cada linha, da melhor para a pior (RN82).</summary>
public enum Cor
{
    Verde = 0,
    Amarelo = 1,
    Vermelho = 2,
}

/// <summary>O texto de cada cor, como no contrato da API de operação.</summary>
public static class Cores
{
    public static string Texto(this Cor cor) => cor switch
    {
        Cor.Vermelho => "vermelho",
        Cor.Amarelo => "amarelo",
        _ => "verde",
    };
}

/// <summary>Os limites do semáforo (RN82). Padrão: vermelho com 60 min de atraso; amarelo com 15 min ou 5% de erro.</summary>
public sealed record LimitesDoSemaforo(TimeSpan AtrasoVermelho, TimeSpan AtrasoAmarelo, double TaxaDeErroAmarela)
{
    public static LimitesDoSemaforo Padrao { get; } = new(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(15), 0.05);

    /// <summary>As falhas da configuração; vazia quando vale.</summary>
    public IReadOnlyList<string> Validar(string secao)
    {
        var falhas = new List<string>();
        if (AtrasoAmarelo <= TimeSpan.Zero)
        {
            falhas.Add($"{secao}:AtrasoAmarelo deve ser maior que zero.");
        }

        if (AtrasoAmarelo >= AtrasoVermelho)
        {
            falhas.Add($"{secao}:AtrasoAmarelo deve ser menor que {secao}:AtrasoVermelho.");
        }

        if (TaxaDeErroAmarela is <= 0 or >= 1)
        {
            falhas.Add($"{secao}:TaxaDeErroAmarela deve ficar entre 0 e 1.");
        }

        return falhas;
    }
}

/// <summary>
/// O que a saúde sabe de uma transmissora (RN81): a fila e o MongoDB (vencidos, o mais antigo, quarentena, bloqueados,
/// total) e as contagens da última hora (coletas, falhas, 429, 423, 529 e entradas em quarentena).
/// </summary>
public sealed record LinhaDaTransmissora(
    string OrganisationId,
    string Nome,
    long Vencidos = 0,
    DateTimeOffset? MaisAntigoEm = null,
    long Coletas = 0,
    long Falhas = 0,
    long Respostas429 = 0,
    long Respostas423 = 0,
    long Respostas529 = 0,
    long EmQuarentena = 0,
    long Bloqueados = 0,
    long TotalDeFluxos = 0,
    long Quarentenas = 0)
{
    /// <summary>A idade do vencido mais antigo na fila; zero sem vencido.</summary>
    public TimeSpan Atraso(DateTimeOffset agora) =>
        MaisAntigoEm is { } mais && agora > mais ? agora - mais : TimeSpan.Zero;

    /// <summary>As coletas que contam falha sobre as coletas terminadas; zero sem coleta.</summary>
    public double TaxaDeErro => Coletas == 0 ? 0 : (double)Falhas / Coletas;
}

/// <summary>O que o semáforo olha além das linhas: as instâncias de coleta ativas e os descartes da última hora.</summary>
public sealed record EntradaDoSemaforo(int InstanciasDeColetaAtivas, long DescartesNaUltimaHora, IReadOnlyList<LinhaDaTransmissora> Linhas);

/// <summary>A cor, o motivo e a cor de cada transmissora.</summary>
public sealed record ResultadoDoSemaforo(Cor Cor, string Motivo, IReadOnlyDictionary<string, Cor> CorPorTransmissora);

/// <summary>
/// O semáforo da RN82: vermelho sem instância de coleta ativa, com atraso acima do limite vermelho ou com descarte;
/// amarelo com atraso acima do limite amarelo ou taxa de erro acima do limite; verde nos demais. O motivo nomeia o pior
/// caso e quantos outros estão na mesma cor.
/// </summary>
public static class Semaforo
{
    public const string TudoEmDia = "Tudo em dia";

    public static ResultadoDoSemaforo Calcular(EntradaDoSemaforo entrada, LimitesDoSemaforo limites, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(limites);
        var casos = new List<Caso>();
        if (entrada.InstanciasDeColetaAtivas == 0)
        {
            casos.Add(new Caso(Cor.Vermelho, 3, 0, "Nenhuma instância de coleta ativa", false));
        }

        if (entrada.DescartesNaUltimaHora > 0)
        {
            var n = entrada.DescartesNaUltimaHora;
            casos.Add(new Caso(Cor.Vermelho, 2, n, string.Create(CultureInfo.InvariantCulture, $"{n} {(n == 1 ? "descarte" : "descartes")} na última hora"), false));
        }

        var porTransmissora = new Dictionary<string, Cor>(StringComparer.Ordinal);
        foreach (var linha in entrada.Linhas)
        {
            var caso = CasoDaLinha(linha, limites, agora);
            porTransmissora[linha.OrganisationId] = caso?.Cor ?? Cor.Verde;
            if (caso is not null)
            {
                casos.Add(caso);
            }
        }

        if (casos.Count == 0)
        {
            return new ResultadoDoSemaforo(Cor.Verde, TudoEmDia, porTransmissora);
        }

        var ordenados = casos
            .OrderByDescending(c => c.Cor)
            .ThenByDescending(c => c.Peso)
            .ThenByDescending(c => c.Medida)
            .ToList();
        var pior = ordenados[0];
        var outros = ordenados.Skip(1).Where(c => c.Cor == pior.Cor).ToList();
        return new ResultadoDoSemaforo(pior.Cor, pior.Texto + Complemento(outros), porTransmissora);
    }

    /// <summary>A duração em horas e minutos: "2 h", "1 h 10 min", "20 min".</summary>
    public static string Duracao(TimeSpan duracao)
    {
        var horas = (long)duracao.TotalHours;
        var minutos = duracao.Minutes;
        if (horas == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{minutos} min");
        }

        return minutos == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{horas} h")
            : string.Create(CultureInfo.InvariantCulture, $"{horas} h {minutos} min");
    }

    private static Caso? CasoDaLinha(LinhaDaTransmissora linha, LimitesDoSemaforo limites, DateTimeOffset agora)
    {
        var atraso = linha.Atraso(agora);
        var textoDoAtraso = $"{linha.Nome} com {Duracao(atraso)} de atraso";
        if (atraso > limites.AtrasoVermelho)
        {
            return new Caso(Cor.Vermelho, 1, atraso.Ticks, textoDoAtraso, true);
        }

        if (atraso > limites.AtrasoAmarelo)
        {
            return new Caso(Cor.Amarelo, 1, atraso.Ticks, textoDoAtraso, true);
        }

        if (linha.TaxaDeErro > limites.TaxaDeErroAmarela)
        {
            var percentual = Math.Round(linha.TaxaDeErro * 100, MidpointRounding.AwayFromZero);
            return new Caso(Cor.Amarelo, 0, (long)percentual, string.Create(CultureInfo.InvariantCulture, $"{linha.Nome} com {percentual}% de erro na última hora"), true);
        }

        return null;
    }

    private static string Complemento(List<Caso> outros)
    {
        if (outros.Count == 0)
        {
            return string.Empty;
        }

        var palavra = outros.TrueForAll(c => c.DeTransmissora)
            ? outros.Count == 1 ? "transmissora" : "transmissoras"
            : outros.Count == 1 ? "caso" : "casos";
        return string.Create(CultureInfo.InvariantCulture, $" (e mais {outros.Count} {palavra})");
    }

    /// <summary>Um caso que pinta o semáforo: a cor, o peso do tipo para desempatar, a medida (atraso, taxa) e o texto.</summary>
    private sealed record Caso(Cor Cor, int Peso, long Medida, string Texto, bool DeTransmissora);
}
