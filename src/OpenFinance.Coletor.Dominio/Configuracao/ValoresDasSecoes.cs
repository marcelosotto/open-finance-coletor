namespace OpenFinance.Coletor.Dominio.Configuracao;

/// <summary>A seção <c>cota</c>: os tetos em porcentagem (RN34).</summary>
public sealed record ValorDaCota(double TetoDaColetaPct, double ParadaPeloTotalPct)
{
    public static ValorDaCota Padrao { get; } = new(20, 70);
}

/// <summary>A seção <c>filtro-mqd</c> (RN74, RN74a).</summary>
public sealed record ValorDoFiltroMqd(IReadOnlyList<string> Metodos, int StatusDe, int StatusAte, bool CorpoNaoVazio, bool SoEndpointDoCatalogo)
{
    public static ValorDoFiltroMqd Padrao { get; } = new(["GET"], 200, 299, true, true);

    public bool Equals(ValorDoFiltroMqd? other) =>
        other is not null && Metodos.SequenceEqual(other.Metodos) && StatusDe == other.StatusDe && StatusAte == other.StatusAte
        && CorpoNaoVazio == other.CorpoNaoVazio && SoEndpointDoCatalogo == other.SoEndpointDoCatalogo;

    public override int GetHashCode() => HashCode.Combine(Metodos.Count, StatusDe, StatusAte, CorpoNaoVazio, SoEndpointDoCatalogo);
}

/// <summary>A seção <c>semaforo</c> (RN82).</summary>
public sealed record ValorDoSemaforo(int VermelhoAtrasoMinutos, int AmareloAtrasoMinutos, double AmareloTaxaDeErroPct)
{
    public static ValorDoSemaforo Padrao { get; } = new(60, 15, 5);
}

/// <summary>A seção <c>coleta</c>. O backoff e as falhas até a quarentena são fixos (spec 006).</summary>
public sealed record ValorDaColeta(int LeaseSegundos, int TetoPorClaim, double FracaoDoTpm, int TimeoutSegundos)
{
    public static ValorDaColeta Padrao { get; } = new(120, 50, 0.9, 15);
}

/// <summary>A seção <c>destinos-de-alerta</c>: só referências a canais, por nível (RN89).</summary>
public sealed record ValorDosDestinos(IReadOnlyList<string> Vermelho, IReadOnlyList<string> Amarelo, IReadOnlyList<string> Informativo)
{
    public static ValorDosDestinos Padrao { get; } = new([], [], []);

    public bool Equals(ValorDosDestinos? other) =>
        other is not null && Vermelho.SequenceEqual(other.Vermelho) && Amarelo.SequenceEqual(other.Amarelo) && Informativo.SequenceEqual(other.Informativo);

    public override int GetHashCode() => HashCode.Combine(Vermelho.Count, Amarelo.Count, Informativo.Count);
}
