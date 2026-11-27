namespace OpenFinance.Coletor.Dominio.Configuracao;

/// <summary>A validação de cada seção (FR-012). Pura: devolve os erros por campo; vazia quando vale.</summary>
public static class ValidacaoDasSecoes
{
    private static readonly string[] MetodosConhecidos = ["GET", "POST", "PUT", "DELETE", "PATCH"];

    public static IReadOnlyList<ErroDeCampo> Validar(ValorDaCota valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        var erros = new List<ErroDeCampo>();
        Porcentagem(erros, "tetoDaColetaPct", valor.TetoDaColetaPct);
        Porcentagem(erros, "paradaPeloTotalPct", valor.ParadaPeloTotalPct);
        if (valor.TetoDaColetaPct > valor.ParadaPeloTotalPct)
        {
            erros.Add(new("tetoDaColetaPct", "o teto da coleta não pode passar da parada pelo total (RN34)."));
        }

        return erros;
    }

    public static IReadOnlyList<ErroDeCampo> Validar(ValorDoFiltroMqd valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        var erros = new List<ErroDeCampo>();
        if (valor.Metodos is null || valor.Metodos.Count == 0)
        {
            erros.Add(new("metodos", "informe ao menos um método."));
        }
        else if (valor.Metodos.FirstOrDefault(m => !MetodosConhecidos.Contains(m, StringComparer.Ordinal)) is { } desconhecido)
        {
            erros.Add(new("metodos", $"método desconhecido: {desconhecido}. Use GET, POST, PUT, DELETE ou PATCH."));
        }

        Status(erros, "statusDe", valor.StatusDe);
        Status(erros, "statusAte", valor.StatusAte);
        if (valor.StatusDe > valor.StatusAte)
        {
            erros.Add(new("statusDe", "o início da faixa de status não pode passar do fim."));
        }

        return erros;
    }

    public static IReadOnlyList<ErroDeCampo> Validar(ValorDoSemaforo valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        var erros = new List<ErroDeCampo>();
        Positivo(erros, "vermelhoAtrasoMinutos", valor.VermelhoAtrasoMinutos);
        Positivo(erros, "amareloAtrasoMinutos", valor.AmareloAtrasoMinutos);
        if (valor.AmareloAtrasoMinutos >= valor.VermelhoAtrasoMinutos)
        {
            erros.Add(new("amareloAtrasoMinutos", "o atraso amarelo deve ser menor que o vermelho (RN82)."));
        }

        if (valor.AmareloTaxaDeErroPct is <= 0 or >= 100 || double.IsNaN(valor.AmareloTaxaDeErroPct))
        {
            erros.Add(new("amareloTaxaDeErroPct", "a taxa de erro amarela deve ficar entre 0 e 100."));
        }

        return erros;
    }

    public static IReadOnlyList<ErroDeCampo> Validar(ValorDaColeta valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        var erros = new List<ErroDeCampo>();
        Positivo(erros, "leaseSegundos", valor.LeaseSegundos);
        Positivo(erros, "tetoPorClaim", valor.TetoPorClaim);
        if (valor.FracaoDoTpm is <= 0 or > 1 || double.IsNaN(valor.FracaoDoTpm))
        {
            erros.Add(new("fracaoDoTpm", "a fração do TPM deve ser maior que 0 e no máximo 1 (RN32)."));
        }

        if (valor.TimeoutSegundos is <= 0 or > 15)
        {
            erros.Add(new("timeoutSegundos", "o timeout deve ficar entre 1 e 15 s (RN39)."));
        }

        return erros;
    }

    public static IReadOnlyList<ErroDeCampo> Validar(ValorDosDestinos valor, IReadOnlyCollection<string> canaisConhecidos)
    {
        ArgumentNullException.ThrowIfNull(valor);
        ArgumentNullException.ThrowIfNull(canaisConhecidos);
        var erros = new List<ErroDeCampo>();
        Canais(erros, "vermelho", valor.Vermelho, canaisConhecidos);
        Canais(erros, "amarelo", valor.Amarelo, canaisConhecidos);
        Canais(erros, "informativo", valor.Informativo, canaisConhecidos);
        return erros;
    }

    private static void Canais(List<ErroDeCampo> erros, string campo, IReadOnlyList<string>? canais, IReadOnlyCollection<string> conhecidos)
    {
        if (canais is null)
        {
            erros.Add(new(campo, "informe a lista de canais, mesmo vazia."));
            return;
        }

        var desconhecidos = canais.Where(c => !conhecidos.Contains(c, StringComparer.Ordinal)).ToList();
        erros.AddRange(desconhecidos.Select(canal => new ErroDeCampo(campo, $"canal desconhecido: {canal}. Use só as referências da lista de canais (RN89).")));
    }

    private static void Porcentagem(List<ErroDeCampo> erros, string campo, double valor)
    {
        if (valor is < 0 or > 100 || double.IsNaN(valor))
        {
            erros.Add(new(campo, "deve ficar entre 0 e 100."));
        }
    }

    private static void Status(List<ErroDeCampo> erros, string campo, int valor)
    {
        if (valor is < 100 or > 599)
        {
            erros.Add(new(campo, "deve ficar entre 100 e 599."));
        }
    }

    private static void Positivo(List<ErroDeCampo> erros, string campo, int valor)
    {
        if (valor <= 0)
        {
            erros.Add(new(campo, "deve ser maior que zero."));
        }
    }
}
