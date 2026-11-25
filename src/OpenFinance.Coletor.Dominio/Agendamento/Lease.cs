namespace OpenFinance.Coletor.Dominio.Agendamento;

/// <summary>
/// A posse temporária de um fluxo por uma instância (RN20, RN21, FR-017). O número cresce a cada claim e separa a
/// posse atual das antigas: uma instância que volta depois de perder o lease não grava mais nada.
/// </summary>
public sealed record Lease(string Dono, long Numero, DateTimeOffset Ate)
{
    public bool ValidoEm(DateTimeOffset agora) => Ate > agora;

    /// <summary>Se esta posse ainda é a gravada: mesmo dono e mesmo número.</summary>
    public bool Mesma(string? dono, long numero) => Dono == dono && Numero == numero;
}

/// <summary>Os tempos do agendador (FR-016, FR-017, FR-020).</summary>
public sealed record RegrasDoAgendamento
{
    public int Teto { get; init; } = 50;

    public TimeSpan Lease { get; init; } = TimeSpan.FromMinutes(2);

    public TimeSpan Renovacao { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan Espera { get; init; } = TimeSpan.FromSeconds(5);

    public int Concorrencia { get; init; } = 4;

    public TimeSpan Supervisao { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Os problemas destas regras. A renovação precisa caber várias vezes no lease.</summary>
    public IReadOnlyList<string> Validar(string secao)
    {
        var falhas = new List<string>();
        if (Teto is < 1 or > 1000)
        {
            falhas.Add($"{secao}:Teto vai de 1 a 1000.");
        }

        if (Lease <= TimeSpan.Zero || Renovacao <= TimeSpan.Zero || Renovacao * 2 > Lease)
        {
            falhas.Add($"{secao}:Renovacao precisa ser positiva e caber ao menos duas vezes no Lease.");
        }

        if (Espera <= TimeSpan.Zero || Supervisao <= TimeSpan.Zero)
        {
            falhas.Add($"{secao}:Espera e Supervisao precisam ser positivas.");
        }

        if (Concorrencia is < 1 or > 64)
        {
            falhas.Add($"{secao}:Concorrencia vai de 1 a 64.");
        }

        return falhas;
    }
}
