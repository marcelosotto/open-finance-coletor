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
