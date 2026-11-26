namespace OpenFinance.Coletor.Dominio.Saude;

/// <summary>Os papéis de um processo do Coletor (spec 001).</summary>
public static class Papeis
{
    public const string Coleta = "coleta";
    public const string Gateway = "gateway";
    public const string Operacao = "operacao";
}

/// <summary>
/// O sinal de vida de uma instância (RN80). Ela é ativa com sinal há até 2 minutos e sem hora de parada; parada de
/// forma normal, conta como parada na hora.
/// </summary>
public sealed record Instancia(
    string Id,
    string Host,
    IReadOnlyList<string> Papeis,
    DateTimeOffset IniciadaEm,
    DateTimeOffset UltimoSinalEm,
    DateTimeOffset? UltimoCicloEm = null,
    DateTimeOffset? ParadaEm = null)
{
    /// <summary>O intervalo do sinal de vida.</summary>
    public static readonly TimeSpan IntervaloDoSinal = TimeSpan.FromSeconds(30);

    /// <summary>Sem sinal há mais que isso, a instância conta como parada.</summary>
    public static readonly TimeSpan LimiteSemSinal = TimeSpan.FromMinutes(2);

    public bool Ativa(DateTimeOffset agora) => ParadaEm is null && agora - UltimoSinalEm <= LimiteSemSinal;

    public bool TemPapel(string papel) => Papeis.Contains(papel, StringComparer.OrdinalIgnoreCase);
}
