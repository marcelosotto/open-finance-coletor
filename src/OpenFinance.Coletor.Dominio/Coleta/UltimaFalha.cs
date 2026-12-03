using System.Text;

namespace OpenFinance.Coletor.Dominio.Coleta;

/// <summary>A chamada que encerrou uma coleta sem sucesso, guardada no fluxo (RN96).</summary>
public sealed record ChamadaQueFalhou(
    string Metodo,
    string Url,
    string? Endpoint,
    int? Status,
    bool Timeout,
    string FapiInteractionId,
    string? FapiRecebido,
    string CorrelationId,
    int Repeticoes,
    DateTimeOffset InicioEm,
    long? DuracaoMs,
    IReadOnlyList<string> ErrosOficiais,
    string? Corpo,
    bool CorpoTruncado,
    string? MotivoSemCorpo);

/// <summary>A última coleta sem sucesso de um fluxo: a hora, o desfecho, o código e a chamada, quando houve (RN96).</summary>
public sealed record UltimaFalha(DateTimeOffset Em, string Desfecho, string? Codigo, ChamadaQueFalhou? Chamada);

/// <summary>O que do corpo da resposta pode ser guardado na última falha (RN96).</summary>
public static class CorpoDaFalha
{
    /// <summary>O teto do corpo guardado, em bytes.</summary>
    public const int Teto = 4096;

    public const string SemResposta = "sem_resposta";
    public const string Vazio = "vazio";
    public const string ForaDoEnvelope = "fora_do_envelope";
    public const string AcimaDoTeto = "acima_do_teto";

    /// <summary>
    /// Só o envelope de erro oficial (um objeto com <c>errors</c> em lista), que não traz dado pessoal, até 4 KB. Um
    /// corpo de dados, mesmo de um 2XX, nunca é guardado.
    /// </summary>
    public static (string? Corpo, bool Truncado, string? Motivo) Guardar(bool houveResposta, ReadOnlyMemory<byte> corpo, bool acimaDoTetoDaCaptura)
    {
        if (!houveResposta)
        {
            return (null, false, SemResposta);
        }

        if (acimaDoTetoDaCaptura)
        {
            return (null, false, AcimaDoTeto);
        }

        if (corpo.IsEmpty)
        {
            return (null, false, Vazio);
        }

        if (!CodigosDeErro.TemEnvelopeDoOpenFinance(corpo))
        {
            return (null, false, ForaDoEnvelope);
        }

        if (corpo.Length <= Teto)
        {
            return (Encoding.UTF8.GetString(corpo.Span), false, null);
        }

        // Corta num limite de caractere UTF-8, sem deixar meio caractere no fim. O envelope começa com "{", então o
        // recuo sempre para antes do começo.
        var fim = Teto;
        while ((corpo.Span[fim] & 0xC0) == 0x80)
        {
            fim--;
        }

        return (Encoding.UTF8.GetString(corpo.Span[..fim]), true, null);
    }
}
