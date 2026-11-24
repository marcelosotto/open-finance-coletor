namespace OpenFinance.Coletor.Captura.Envio.Dominio;

/// <summary>
/// Espera entre tentativas (RN63, research R8): na tentativa n, base = min(teto, base × 2^(n−1)) e a
/// espera fica entre base/2 e base, pelo sorteio. Com <c>Retry-After</c>, vale o maior entre o pedido e o
/// calculado, sem o teto.
/// </summary>
public static class PoliticaDeRepeticao
{
    /// <param name="tentativa">A tentativa que acabou de falhar, a partir de 1.</param>
    /// <param name="sorteio">Valor entre 0 (inclusive) e 1 (exclusive).</param>
    public static TimeSpan Espera(int tentativa, TimeSpan baseDaEspera, TimeSpan teto, double sorteio, TimeSpan? retryAfter = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tentativa, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(sorteio);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sorteio, 1);

        var expoente = Math.Min(tentativa - 1, 30);
        var bruta = baseDaEspera.Ticks * Math.Pow(2, expoente);
        var limite = Math.Min(bruta, teto.Ticks);
        var calculada = TimeSpan.FromTicks((long)((limite / 2) + (sorteio * limite / 2)));
        return retryAfter is { } pedido && pedido > calculada ? pedido : calculada;
    }

    /// <summary>O <c>Retry-After</c> como espera a partir de agora: segundos ou data HTTP. Nulo se ausente ou inválido.</summary>
    public static TimeSpan? LerRetryAfter(TimeSpan? delta, DateTimeOffset? data, DateTimeOffset agora)
    {
        if (delta is { } segundos)
        {
            return segundos < TimeSpan.Zero ? TimeSpan.Zero : segundos;
        }

        if (data is { } quando)
        {
            var espera = quando - agora;
            return espera < TimeSpan.Zero ? TimeSpan.Zero : espera;
        }

        return null;
    }

    /// <summary>O instante da próxima tentativa, ou nulo quando ela cairia depois do prazo de envio.</summary>
    public static DateTimeOffset? ProximaTentativa(DateTimeOffset agora, TimeSpan espera, DateTimeOffset prazoAte)
    {
        var proxima = agora + espera;
        return proxima >= prazoAte ? null : proxima;
    }
}
