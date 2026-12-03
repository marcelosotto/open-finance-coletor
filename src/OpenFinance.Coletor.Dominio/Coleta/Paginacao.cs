using System.Text.Json;

namespace OpenFinance.Coletor.Dominio.Coleta;

/// <summary>
/// Leva o <c>links.next</c> do banco ao proxy (RN41, research R3): o mesmo caminho, a partir de
/// <c>/open-banking/</c>, e a mesma consulta, sem mudar nada. Só o endereço de entrada é o do proxy.
/// </summary>
public static class ProximaPagina
{
    public const string Raiz = "/open-banking/";

    /// <summary>O caminho e a consulta do <c>next</c> a partir de <c>/open-banking/</c>, ou nulo se não houver.</summary>
    public static string? ParaOProxy(string? next)
    {
        if (string.IsNullOrWhiteSpace(next))
        {
            return null;
        }

        var inicio = next.IndexOf(Raiz, StringComparison.Ordinal);
        return inicio < 0 ? null : next[inicio..];
    }
}

/// <summary>O que uma página trouxe: os registros, os identificadores, o total declarado e o <c>next</c>.</summary>
public sealed record ResumoDaPagina(int Registros, IReadOnlyList<string> Identificadores, int? TotalDeclarado, int? PaginasDeclaradas, string? Next);

/// <summary>Lê uma página da resposta oficial (RN46): <c>data</c>, <c>meta.totalRecords</c>, <c>meta.totalPages</c> e <c>links.next</c>.</summary>
public static class LeituraDaPagina
{
    /// <summary>O código de erro de uma resposta 2XX sem <c>data</c>.</summary>
    public const string RespostaSemDados = "resposta_sem_dados";

    /// <summary>
    /// Se a resposta 2XX serve como página: um JSON com <c>data</c> lista ou objeto, como no 200 de todos os contratos
    /// de dados. O 202 sem corpo da API de Recursos ("Requisição foi recebida") e um corpo fora do formato não servem
    /// (RN46a).
    /// </summary>
    public static bool TemDados(ReadOnlySpan<byte> corpo)
    {
        if (corpo.IsEmpty)
        {
            return false;
        }

        try
        {
            var leitor = new Utf8JsonReader(corpo);
            using var documento = JsonDocument.ParseValue(ref leitor);
            return documento.RootElement.ValueKind == JsonValueKind.Object
                && documento.RootElement.TryGetProperty("data", out var dados)
                && dados.ValueKind is JsonValueKind.Array or JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static ResumoDaPagina Ler(JsonElement raiz, string campoDoId)
    {
        var identificadores = new List<string>();
        var registros = 0;
        if (raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("data", out var dados))
        {
            if (dados.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in dados.EnumerateArray())
                {
                    registros++;
                    if (Texto(item, campoDoId) is { } id)
                    {
                        identificadores.Add(id);
                    }
                }
            }
            else if (dados.ValueKind == JsonValueKind.Object)
            {
                // Uma foto, como os pagamentos de empréstimo (RN14).
                registros = 1;
            }
        }

        int? total = null;
        int? paginas = null;
        string? next = null;
        if (raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("meta", out var meta) && meta.ValueKind == JsonValueKind.Object)
        {
            total = Inteiro(meta, "totalRecords");
            paginas = Inteiro(meta, "totalPages");
        }

        if (raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Object)
        {
            next = Texto(links, "next");
        }

        return new ResumoDaPagina(registros, identificadores, total, paginas, next);
    }

    private static string? Texto(JsonElement objeto, string campo) =>
        objeto.ValueKind == JsonValueKind.Object && objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()
            : null;

    private static int? Inteiro(JsonElement objeto, string campo) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out var numero) ? numero : null;
}

/// <summary>Os desfechos de uma coleta e o próximo vencimento de cada um (FR-007).</summary>
public static class DesfechoDaColeta
{
    public const string Sucesso = "sucesso";
    public const string SemCota = "sem_cota";
    public const string LimiteMensal = "limite_mensal";
    public const string AguardandoRetry = "aguardando_retry";
    public const string FalhaTransitoria = "falha_transitoria";
    public const string Timeout = "timeout";
    public const string PaginacaoRecusada = "paginacao_recusada";
    public const string NaoAutorizado = "nao_autorizado";
    public const string FalhaNoEnvio = "falha_no_envio";
    public const string ParametroInvalido = "parametro_invalido";
    public const string RecursoIndisponivelTemporario = "recurso_indisponivel_temporario";
    public const string RecursoIndisponivel = "recurso_indisponivel";

    /// <summary>O 202 da API de Recursos dentro do prazo de preparação: não é falha (RN46b).</summary>
    public const string EmPreparacao = "em_preparacao";

    /// <summary>A espera do <c>falha_no_envio</c> e o primeiro passo do backoff da RN50.</summary>
    public static readonly TimeSpan EsperaDeFalha = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan RetryPadrao = TimeSpan.FromSeconds(60);

    /// <summary>O próximo vencimento do desfecho. No sucesso, a periodicidade decide e o resultado é nulo.</summary>
    public static DateTimeOffset? ProximoVencimento(string desfecho, DateTimeOffset agora, TimeSpan? retryAfter = null) => desfecho switch
    {
        Sucesso => null,
        SemCota or LimiteMensal => MesDaCota.InicioDoMesSeguinte(agora),
        AguardandoRetry => agora + (retryAfter ?? RetryPadrao),
        _ => agora + EsperaDeFalha,
    };
}
