using System.Globalization;

namespace OpenFinance.Coletor.Dominio.Agendamento;

/// <summary>
/// A periodicidade dos fluxos, em dias (<c>P1D</c>, <c>P6D</c>, <c>P7D</c>) ou meses do calendário (<c>P1M</c>),
/// e o próximo vencimento (FR-019).
/// </summary>
public static class Vencimento
{
    /// <summary>Se o texto é uma periodicidade aceita: <c>P{n}D</c> ou <c>P{n}M</c>, com n de 1 a 366.</summary>
    public static bool Valida(string? periodicidade) => Ler(periodicidade) is not null;

    /// <summary>O próximo vencimento a partir de <paramref name="desde"/>. A periodicidade precisa ser válida.</summary>
    public static DateTimeOffset Proximo(DateTimeOffset desde, string periodicidade)
    {
        var (quantidade, meses) = Ler(periodicidade) ?? throw new ArgumentException($"periodicidade inválida: {periodicidade}.", nameof(periodicidade));
        return meses ? desde.AddMonths(quantidade) : desde.AddDays(quantidade);
    }

    private static (int Quantidade, bool Meses)? Ler(string? texto)
    {
        if (texto is null || texto.Length < 3 || texto[0] != 'P' || (texto[^1] != 'D' && texto[^1] != 'M'))
        {
            return null;
        }

        if (!int.TryParse(texto.AsSpan(1, texto.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var quantidade) || quantidade is < 1 or > 366)
        {
            return null;
        }

        return (quantidade, texto[^1] == 'M');
    }
}
