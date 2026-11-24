using System.Security.Cryptography;
using System.Text;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Contrato;

/// <summary>
/// <c>eventId</c> determinístico (RN61): UUID v5 (RFC 9562) com o namespace do Coletor e o nome
/// <c>{eventType}:{captureId}</c>, ou <c>paginacao.concluida:{correlationId}</c>
/// (contrato de envio, chave de idempotência).
/// </summary>
public static class IdDoEvento
{
    /// <summary>Namespace fixo do Coletor.</summary>
    public static readonly Guid Namespace = new("0338b241-8e4e-4b16-9f35-0eed76751e51");

    /// <summary>O <c>eventId</c> de um evento de uma chamada capturada.</summary>
    public static Guid De(string eventType, Guid captureId)
    {
        ArgumentException.ThrowIfNullOrEmpty(eventType);
        return V5($"{eventType}:{captureId:D}");
    }

    /// <summary>O <c>eventId</c> de <c>paginacao.concluida</c>.</summary>
    public static Guid DaPaginacao(string correlationId)
    {
        ArgumentException.ThrowIfNullOrEmpty(correlationId);
        return V5($"{TiposDeEvento.PaginacaoConcluida}:{correlationId}");
    }

    private static Guid V5(string nome)
    {
        var bytesDoNome = Encoding.UTF8.GetBytes(nome);
        var entrada = new byte[16 + bytesDoNome.Length];
        Namespace.TryWriteBytes(entrada, bigEndian: true, out _);
        bytesDoNome.CopyTo(entrada, 16);

#pragma warning disable CA5350 // O UUID v5 é definido com SHA-1 (RFC 9562). Não é uso criptográfico.
        var hash = SHA1.HashData(entrada);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}
