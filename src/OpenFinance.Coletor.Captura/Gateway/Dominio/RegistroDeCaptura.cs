using System.Collections.Frozen;

namespace OpenFinance.Coletor.Captura.Gateway.Dominio;

/// <summary>
/// O que o caminho da chamada guarda para a medição (data-model.md). Nunca leva cabeçalho de credencial
/// (RN73): só os campos de que a medição precisa.
/// </summary>
public sealed record RegistroDeCaptura
{
    public required Guid CaptureId { get; init; }

    public required string ConsentId { get; init; }

    public required string Metodo { get; init; }

    /// <summary>Começa por <c>/open-banking/</c>, ou é <c>/token</c> ou <c>/register</c>. Sem query.</summary>
    public required string Rota { get; init; }

    /// <summary>Com o <c>?</c> inicial, ou vazia.</summary>
    public string Query { get; init; } = string.Empty;

    public string? FapiEnviado { get; init; }

    public string? FapiRecebido { get; init; }

    public required DateTimeOffset Timestamp { get; init; }

    public DateTimeOffset? PrimeiroByte { get; init; }

    public required DateTimeOffset Fim { get; init; }

    public required DesfechoDoRepasse Desfecho { get; init; }

    public int? Status { get; init; }

    public long BytesDaResposta { get; init; }

    /// <summary>Só quando pode ir ao MQD, até o teto, ou até 64 KB num 4XX ou 5XX, para o <c>errorCodes</c>.</summary>
    public ReadOnlyMemory<byte>? Corpo { get; init; }

    public bool CorpoAcimaDoTeto { get; init; }

    /// <summary>O <c>Content-Encoding</c> da resposta, para descomprimir a cópia.</summary>
    public string? CodificacaoDoCorpo { get; init; }
}

/// <summary>Cabeçalhos de salto (RFC 9110), que não passam pelo gateway em nenhum sentido.</summary>
public static class CabecalhosDeSalto
{
    private static readonly FrozenSet<string> Nomes = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase, "Connection", "Keep-Alive", "Proxy-Connection", "TE", "Trailer", "Transfer-Encoding", "Upgrade");

    /// <summary>Verdadeiro para um cabeçalho de salto.</summary>
    public static bool EhDeSalto(string nome) => Nomes.Contains(nome);

    /// <summary>O cabeçalho da requisição vai ao proxy: nem de salto nem <c>Host</c>.</summary>
    public static bool PassaAoProxy(string nome) => !EhDeSalto(nome) && !string.Equals(nome, "Host", StringComparison.OrdinalIgnoreCase);
}
