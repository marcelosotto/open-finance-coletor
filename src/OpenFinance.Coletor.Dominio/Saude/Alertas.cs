using System.Globalization;

namespace OpenFinance.Coletor.Dominio.Saude;

/// <summary>Os três níveis da plataforma (RN89): crítica vira vermelho, alta vira amarelo e média vira informativo.</summary>
public static class NiveisDeAlerta
{
    public const string Vermelho = "vermelho";
    public const string Amarelo = "amarelo";
    public const string Informativo = "informativo";
}

/// <summary>Os estados de um alerta (RN89).</summary>
public static class EstadosDoAlerta
{
    public const string Aberto = "aberto";
    public const string Resolvido = "resolvido";
}

/// <summary>Os tipos de alerta do guia de operação, com o nível de cada um (FR-014).</summary>
public static class TiposDeAlerta
{
    public const string NenhumaInstanciaAtiva = "nenhuma_instancia_ativa";
    public const string Descarte = "descarte";
    public const string EnvioDesistido = "envio_desistido";
    public const string AtrasoDeEnvio = "atraso_de_envio";
    public const string IngestorRecusando = "ingestor_recusando";
    public const string AtrasoDaColeta = "atraso_da_coleta";
    public const string ParametroInvalido = "parametro_invalido";
    public const string QuarentenaEmMassa = "quarentena_em_massa";
}

/// <summary>Os limites dos alertas do guia de operação.</summary>
public sealed record LimitesDosAlertas(TimeSpan AtrasoDaColeta, TimeSpan AtrasoDeEnvio, double QuarentenaEmMassa, TimeSpan Janela)
{
    public static LimitesDosAlertas Padrao { get; } = new(TimeSpan.FromMinutes(60), TimeSpan.FromSeconds(60), 0.01, TimeSpan.FromMinutes(5));

    public IReadOnlyList<string> Validar(string secao)
    {
        var falhas = new List<string>();
        if (AtrasoDaColeta <= TimeSpan.Zero)
        {
            falhas.Add($"{secao}:AtrasoDaColeta deve ser maior que zero.");
        }

        if (AtrasoDeEnvio <= TimeSpan.Zero)
        {
            falhas.Add($"{secao}:AtrasoDeEnvio deve ser maior que zero.");
        }

        if (QuarentenaEmMassa is <= 0 or >= 1)
        {
            falhas.Add($"{secao}:QuarentenaEmMassa deve ficar entre 0 e 1.");
        }

        if (Janela < TimeSpan.FromMinutes(1))
        {
            falhas.Add($"{secao}:Janela deve ter pelo menos 1 minuto.");
        }

        return falhas;
    }
}

/// <summary>Um alerta que deve estar aberto agora: tipo, transmissora (quando houver), nível e um detalhe sem dado de cliente.</summary>
public sealed record AlertaDesejado(string Tipo, string? Transmissora, string Nivel, string Detalhe);

/// <summary>
/// O que a conferência dos alertas olha: as instâncias de coleta ativas, as contagens da janela (descartes,
/// desistências, recusas dos ingestores, 422 de parâmetro), a idade do evento mais antigo do buffer e as linhas das
/// transmissoras (atraso e quarentena da última hora).
/// </summary>
public sealed record EntradaDosAlertas(
    int InstanciasDeColetaAtivas,
    long DescartesNaJanela,
    long DesistenciasNaJanela,
    long RecusasNaJanela,
    long ParametrosInvalidosNaJanela,
    TimeSpan? IdadeDoMaisAntigoDoBuffer,
    IReadOnlyList<LinhaDaTransmissora> Linhas);

/// <summary>As condições da tabela de alertas do guia de operação (FR-014).</summary>
public static class CondicoesDeAlerta
{
    public static IReadOnlyList<AlertaDesejado> Avaliar(EntradaDosAlertas entrada, LimitesDosAlertas limites, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(limites);
        var janela = Semaforo.Duracao(limites.Janela);
        var alertas = new List<AlertaDesejado>();
        if (entrada.InstanciasDeColetaAtivas == 0)
        {
            alertas.Add(new AlertaDesejado(TiposDeAlerta.NenhumaInstanciaAtiva, null, NiveisDeAlerta.Vermelho, "Nenhuma instância de coleta com sinal de vida nos últimos 2 minutos"));
        }

        if (entrada.DescartesNaJanela > 0)
        {
            alertas.Add(new AlertaDesejado(TiposDeAlerta.Descarte, null, NiveisDeAlerta.Vermelho, Texto($"{entrada.DescartesNaJanela} descartes nos últimos {janela}")));
        }

        if (entrada.DesistenciasNaJanela > 0)
        {
            alertas.Add(new AlertaDesejado(TiposDeAlerta.EnvioDesistido, null, NiveisDeAlerta.Vermelho, Texto($"{entrada.DesistenciasNaJanela} eventos com envio desistido nos últimos {janela}")));
        }

        if (entrada.IdadeDoMaisAntigoDoBuffer is { } idade && idade > limites.AtrasoDeEnvio)
        {
            alertas.Add(new AlertaDesejado(TiposDeAlerta.AtrasoDeEnvio, null, NiveisDeAlerta.Amarelo, Texto($"Evento mais antigo do buffer com {(long)idade.TotalSeconds} s")));
        }

        if (entrada.RecusasNaJanela > 0)
        {
            alertas.Add(new AlertaDesejado(TiposDeAlerta.IngestorRecusando, null, NiveisDeAlerta.Amarelo, Texto($"{entrada.RecusasNaJanela} eventos recusados pelos ingestores nos últimos {janela}")));
        }

        if (entrada.ParametrosInvalidosNaJanela > 0)
        {
            alertas.Add(new AlertaDesejado(TiposDeAlerta.ParametroInvalido, null, NiveisDeAlerta.Informativo, Texto($"{entrada.ParametrosInvalidosNaJanela} respostas 422 de parâmetro nos últimos {janela}")));
        }

        foreach (var linha in entrada.Linhas)
        {
            var atraso = linha.Atraso(agora);
            if (atraso > limites.AtrasoDaColeta)
            {
                alertas.Add(new AlertaDesejado(TiposDeAlerta.AtrasoDaColeta, linha.OrganisationId, NiveisDeAlerta.Amarelo, $"{linha.Nome} com {Semaforo.Duracao(atraso)} de atraso"));
            }

            if (linha.TotalDeFluxos > 0 && linha.Quarentenas > linha.TotalDeFluxos * limites.QuarentenaEmMassa)
            {
                alertas.Add(new AlertaDesejado(TiposDeAlerta.QuarentenaEmMassa, linha.OrganisationId, NiveisDeAlerta.Informativo, Texto($"{linha.Nome} com {linha.Quarentenas} de {linha.TotalDeFluxos} fluxos em quarentena na última hora")));
            }
        }

        return alertas;
    }

    private static string Texto(FormattableString texto) => texto.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A janela das fotos para os gráficos: até 24 h, com o fim depois do início (FR-013).</summary>
public static class JanelaDaSerie
{
    public static readonly TimeSpan Maximo = TimeSpan.FromHours(24);

    /// <summary>O motivo da recusa, ou nulo quando a janela vale.</summary>
    public static string? Validar(DateTimeOffset de, DateTimeOffset ate)
    {
        if (ate <= de)
        {
            return "O fim do intervalo deve vir depois do início.";
        }

        return ate - de > Maximo ? "O intervalo deve ter no máximo 24 h." : null;
    }

    /// <summary>O minuto cheio de uma hora, em UTC.</summary>
    public static DateTimeOffset Minuto(DateTimeOffset em)
    {
        var utc = em.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, TimeSpan.Zero);
    }
}
