using System.Globalization;
using System.Text;

namespace OpenFinance.Coletor.Dominio.Configuracao;

/// <summary>As seções da configuração da API de operação (UC17, data model da spec 008).</summary>
public static class Secoes
{
    public const string Fluxos = "fluxos";
    public const string Cota = "cota";
    public const string FiltroMqd = "filtro-mqd";
    public const string Semaforo = "semaforo";
    public const string Coleta = "coleta";
    public const string DestinosDeAlerta = "destinos-de-alerta";

    /// <summary>O histórico das transmissoras usa esta seção, com o <c>organisationId</c> na chave.</summary>
    public const string Transmissoras = "transmissoras";

    public static IReadOnlyList<string> Todas { get; } = [Fluxos, Cota, FiltroMqd, Semaforo, Coleta, DestinosDeAlerta];

    public static bool Existe(string? secao) => secao is not null && Todas.Contains(secao, StringComparer.Ordinal);
}

/// <summary>Um erro de validação, com o campo, para o <c>errors[]</c> do 422.</summary>
public sealed record ErroDeCampo(string Campo, string Mensagem);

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

/// <summary>O <c>ETag</c> de uma seção ou transmissora: a versão entre aspas (research R5).</summary>
public static class EtagDaVersao
{
    public static string Formatar(long versao) => string.Create(CultureInfo.InvariantCulture, $"\"{versao}\"");

    /// <summary>A versão do <c>If-Match</c>; nulo quando mal formado (conta como versão diferente).</summary>
    public static long? Ler(string? ifMatch)
    {
        if (ifMatch is null)
        {
            return null;
        }

        var texto = ifMatch.Trim();
        if (texto.StartsWith("W/", StringComparison.Ordinal) || texto.Length < 3 || texto[0] != '"' || texto[^1] != '"')
        {
            return null;
        }

        return long.TryParse(texto.AsSpan(1, texto.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var versao) && versao > 0 ? versao : null;
    }
}

/// <summary>O cursor não decodifica ou é de outra rota (FR-005).</summary>
public sealed class CursorInvalidoException : Exception
{
    public CursorInvalidoException()
        : base("o cursor é inválido para esta lista.")
    {
    }

    public CursorInvalidoException(string message)
        : base(message)
    {
    }

    public CursorInvalidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>O cursor opaco das listas: base64url de <c>{rota}|{chave}</c> (research R8).</summary>
public static class Cursor
{
    public static string Codificar(string rota, string chave)
    {
        ArgumentNullException.ThrowIfNull(rota);
        ArgumentNullException.ThrowIfNull(chave);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(rota + "|" + chave)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>A chave do cursor; nula sem cursor; <see cref="CursorInvalidoException"/> se não decodifica ou é de outra rota.</summary>
    public static string? Ler(string rota, string? cursor)
    {
        ArgumentNullException.ThrowIfNull(rota);
        if (string.IsNullOrEmpty(cursor))
        {
            return null;
        }

        string texto;
        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
            texto = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
        }
        catch (FormatException erro)
        {
            throw new CursorInvalidoException("o cursor é inválido para esta lista.", erro);
        }

        var prefixo = rota + "|";
        return texto.StartsWith(prefixo, StringComparison.Ordinal) && texto.Length > prefixo.Length
            ? texto[prefixo.Length..]
            : throw new CursorInvalidoException();
    }
}
