namespace OpenFinance.Coletor.Dominio.Coleta;

/// <summary>O TPM pela classe do endpoint e, na alta, pelas faixas oficiais do QCA (RN31).</summary>
public static class FaixaDeTpm
{
    /// <summary>O TPM da alta pela quantidade de consentimentos ativos.</summary>
    public static int Alta(long qca)
    {
        if (qca <= 1_000_000)
        {
            return 2_500;
        }

        if (qca <= 2_000_000)
        {
            return 5_000;
        }

        if (qca <= 3_000_000)
        {
            return 8_000;
        }

        if (qca <= 6_000_000)
        {
            return 10_000;
        }

        var faixas = (qca - 6_000_000 + 1_999_999) / 2_000_000;
        return (int)(10_000 + (2_000 * faixas));
    }

    /// <summary>O teto por minuto que a coleta usa: o TPM vezes a fração, e vezes o freio depois de um 529 (RN32, RN38).</summary>
    public static int Teto(int tpm, double fracao, double freio = 1.0) => Math.Max(1, (int)Math.Floor(tpm * fracao * freio));
}

/// <summary>O mês da cota: o civil de Brasília (RN37, PA02).</summary>
public static class MesDaCota
{
    public static string Chave(DateTimeOffset agora) => agora.ToOffset(FusoDaColeta.Brasilia).ToString("yyyyMM", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A meia-noite de Brasília do primeiro dia do mês seguinte.</summary>
    public static DateTimeOffset InicioDoMesSeguinte(DateTimeOffset agora)
    {
        var local = agora.ToOffset(FusoDaColeta.Brasilia);
        var primeiro = new DateTimeOffset(local.Year, local.Month, 1, 0, 0, 0, FusoDaColeta.Brasilia);
        return primeiro.AddMonths(1);
    }
}

/// <summary>Os tetos da cota (RN34) e a periodicidade que cabe nela (RN17).</summary>
public static class TetosDaCota
{
    /// <summary>Quantas respostas 2XX a coleta pode receber no mês.</summary>
    public static int DaColeta(int limiteMensal, double teto) => (int)Math.Floor(limiteMensal * teto);

    /// <summary>Até quanto o consumo total da instituição pode chegar antes de a coleta parar.</summary>
    public static int DaInstituicao(int limiteMensal, double teto) => (int)Math.Floor(limiteMensal * teto);

    /// <summary>Quantas coletas a periodicidade agenda num mês: 30 dividido pelos dias, ou uma por mês por mês.</summary>
    public static int ColetasNoMes(string periodicidade)
    {
        ArgumentNullException.ThrowIfNull(periodicidade);
        var numero = int.Parse(periodicidade.AsSpan(1, periodicidade.Length - 2), System.Globalization.CultureInfo.InvariantCulture);
        return periodicidade[^1] == 'M' ? 1 : (int)Math.Ceiling(30.0 / numero);
    }

    /// <summary>Se a periodicidade cabe no teto da coleta (RN17). Um endpoint sem limite mensal sempre cabe.</summary>
    public static bool Cabe(string periodicidade, int? limiteMensal, double tetoDaColeta) =>
        limiteMensal is not { } limite || ColetasNoMes(periodicidade) <= DaColeta(limite, tetoDaColeta);
}
