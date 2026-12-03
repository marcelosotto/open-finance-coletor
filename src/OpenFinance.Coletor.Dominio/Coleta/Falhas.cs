using System.Text.Json;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Dominio.Coleta;

/// <summary>
/// O que a política decide para o fluxo depois de uma coleta (UC07). <see cref="ProximoVencimento"/> nulo, sem estado
/// novo, quer dizer a periodicidade do fluxo. Com estado novo, o vencimento não muda: a reativação põe para agora.
/// </summary>
public sealed record ReacaoAoDesfecho(int FalhasSeguidas, DateTimeOffset? ProximoVencimento, string? EstadoNovo = null, string? Motivo = null);

/// <summary>A tabela de desfechos do UC07: contagem de falhas, backoff, quarentena e bloqueio (RN36 a RN39, RN50 a RN54).</summary>
public static class PoliticaDeDesfecho
{
    /// <summary>Na quinta falha seguida, o fluxo vai para a quarentena (RN51).</summary>
    public const int FalhasParaQuarentena = 5;

    /// <summary>A variação do backoff: ±20% (RN50).</summary>
    public const double Variacao = 0.2;

    private static readonly TimeSpan[] Passos =
    [
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(2),
        TimeSpan.FromHours(6),
        TimeSpan.FromHours(24),
    ];

    /// <summary>O passo do backoff para a contagem anterior à falha: 5 min, 30 min, 2 h, 6 h e 24 h, o teto.</summary>
    public static TimeSpan Espera(int falhasAnteriores) => Passos[Math.Clamp(falhasAnteriores, 0, Passos.Length - 1)];

    /// <summary>O maior passo do backoff, usado no recurso temporariamente indisponível (RN53).</summary>
    public static TimeSpan MaiorPasso => Passos[^1];

    /// <summary>Se o desfecho conta como falha transitória (RN50, RN54).</summary>
    public static bool ContaFalha(string desfecho) => desfecho is not (
        DesfechoDaColeta.Sucesso
        or DesfechoDaColeta.AguardandoRetry
        or DesfechoDaColeta.SemCota
        or DesfechoDaColeta.EmPreparacao
        or DesfechoDaColeta.LimiteMensal
        or DesfechoDaColeta.FalhaNoEnvio
        or DesfechoDaColeta.RecursoIndisponivelTemporario
        or DesfechoDaColeta.NaoAutorizado
        or DesfechoDaColeta.RecursoIndisponivel);

    /// <summary>
    /// Aplica a tabela. <paramref name="vencimentoDaExecucao"/> é o que a execução já calculou (o <c>Retry-After</c>, o
    /// mês seguinte); <paramref name="sorteio"/> é um número entre -1 e 1 para a variação.
    /// </summary>
    public static ReacaoAoDesfecho Aplicar(string desfecho, int falhasAnteriores, DateTimeOffset agora, DateTimeOffset? vencimentoDaExecucao, double sorteio)
    {
        var falhas = Math.Max(falhasAnteriores, 0);
        switch (desfecho)
        {
            case DesfechoDaColeta.Sucesso:
                return new ReacaoAoDesfecho(0, null);
            case DesfechoDaColeta.AguardandoRetry:
                return new ReacaoAoDesfecho(falhas, vencimentoDaExecucao ?? agora + DesfechoDaColeta.RetryPadrao);
            case DesfechoDaColeta.EmPreparacao:
                return new ReacaoAoDesfecho(falhas, vencimentoDaExecucao ?? agora + PreparacaoDosRecursos.EsperaMinima);
            case DesfechoDaColeta.SemCota or DesfechoDaColeta.LimiteMensal:
                return new ReacaoAoDesfecho(falhas, vencimentoDaExecucao ?? MesDaCota.InicioDoMesSeguinte(agora));
            case DesfechoDaColeta.FalhaNoEnvio:
                return new ReacaoAoDesfecho(falhas, agora + DesfechoDaColeta.EsperaDeFalha);
            case DesfechoDaColeta.RecursoIndisponivelTemporario:
                return new ReacaoAoDesfecho(falhas, agora + MaiorPasso);
            case DesfechoDaColeta.NaoAutorizado:
                return new ReacaoAoDesfecho(falhas, null, EstadosDoFluxo.Bloqueado, MotivosDoFluxo.NaoAutorizado);
            case DesfechoDaColeta.RecursoIndisponivel:
                return new ReacaoAoDesfecho(falhas, null, EstadosDoFluxo.Bloqueado, MotivosDoFluxo.RecursoIndisponivel);
        }

        // Falha transitória, timeout, paginação recusada, 422 de parâmetro e qualquer desfecho desconhecido.
        var novas = falhas + 1;
        if (novas >= FalhasParaQuarentena)
        {
            return new ReacaoAoDesfecho(novas, null, EstadosDoFluxo.EmQuarentena, MotivosDoFluxo.FalhasSeguidas);
        }

        var espera = Espera(falhas) * (1 + (Variacao * Math.Clamp(sorteio, -1, 1)));
        return new ReacaoAoDesfecho(novas, agora + espera);
    }
}

/// <summary>Os códigos do envelope de erro do Open Finance (<c>errors[].code</c>), para o 401, o 403 e o 422 (R4, R5).</summary>
public static class CodigosDeErro
{
    public const string RecursoTemporariamenteIndisponivel = "STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE";
    public const string RecursoPendenteDeAutorizacao = "STATUS_RESOURCE_PENDING_AUTHORISATION";
    public const string RecursoIndisponivel = "STATUS_RESOURCE_UNAVAILABLE";
    public const string ParametroInvalido = "PARAMETRO_INVALIDO";
    public const string ParametroNaoInformado = "PARAMETRO_NAO_INFORMADO";

    /// <summary>Os <c>errors[].code</c> do corpo. Vazio se o corpo não estiver no envelope.</summary>
    public static IReadOnlyList<string> Ler(ReadOnlyMemory<byte> corpo)
    {
        var codigos = new List<string>();
        if (Erros(corpo, codigos) is false)
        {
            return [];
        }

        return codigos;
    }

    /// <summary>Se o corpo está no envelope de erro do Open Finance: um objeto com <c>errors</c> em lista.</summary>
    public static bool TemEnvelopeDoOpenFinance(ReadOnlyMemory<byte> corpo) => Erros(corpo, null);

    /// <summary>O desfecho de um 403 pelo código (RN53). Sem um dos três códigos, nulo.</summary>
    public static string? DesfechoDo403(IReadOnlyList<string> codigos)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        for (var i = 0; i < codigos.Count; i++)
        {
            switch (codigos[i])
            {
                case RecursoIndisponivel:
                    return DesfechoDaColeta.RecursoIndisponivel;
                case RecursoTemporariamenteIndisponivel or RecursoPendenteDeAutorizacao:
                    return DesfechoDaColeta.RecursoIndisponivelTemporario;
            }
        }

        return null;
    }

    /// <summary>O código de parâmetro de um 422 (RN54), ou nulo.</summary>
    public static string? ParametroDo422(IReadOnlyList<string> codigos)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        for (var i = 0; i < codigos.Count; i++)
        {
            if (codigos[i] is ParametroInvalido or ParametroNaoInformado)
            {
                return codigos[i];
            }
        }

        return null;
    }

    private static bool Erros(ReadOnlyMemory<byte> corpo, List<string>? codigos)
    {
        if (corpo.IsEmpty)
        {
            return false;
        }

        try
        {
            using var documento = JsonDocument.Parse(corpo);
            if (documento.RootElement.ValueKind != JsonValueKind.Object
                || !documento.RootElement.TryGetProperty("errors", out var erros)
                || erros.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            if (codigos is not null)
            {
                var itens = erros.GetArrayLength();
                for (var i = 0; i < itens; i++)
                {
                    var erro = erros[i];
                    if (erro.ValueKind == JsonValueKind.Object && erro.TryGetProperty("code", out var codigo) && codigo.ValueKind == JsonValueKind.String)
                    {
                        codigos.Add(codigo.GetString()!);
                    }
                }
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
