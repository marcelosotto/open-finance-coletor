using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Captura.Gateway.Dominio;

/// <summary>Como o repasse terminou.</summary>
public enum DesfechoDoRepasse
{
    Resposta,
    Timeout,
    FalhaDeConexao,

    /// <summary>O sistema desistiu antes de o gateway repassar: nada foi enviado ao proxy.</summary>
    CanceladaAntesDoEnvio,
}

/// <summary>Os números da chamada para o evento, pela PCM da release 2026D (RN06, RN06a).</summary>
public sealed record Medida(DateTimeOffset Timestamp, int? StatusCode, string Outcome, long ProcessTimespan, long? TimeToFirstByte);

/// <summary>Calcula a medida a partir dos instantes do repasse. É pura.</summary>
public static class MedidaDaChamada
{
    public static Medida Calcular(
        DesfechoDoRepasse desfecho, int? status, DateTimeOffset envio, DateTimeOffset? primeiroByte, DateTimeOffset fim)
    {
        var total = Math.Max(1, (long)Math.Round((fim - envio).TotalMilliseconds));
        long? primeiro = primeiroByte is { } p ? Math.Max(0, (long)Math.Round((p - envio).TotalMilliseconds)) : null;
        return desfecho switch
        {
            DesfechoDoRepasse.Resposta => new Medida(envio, status, Desfechos.Response, total, primeiro),
            DesfechoDoRepasse.Timeout => new Medida(envio, 408, Desfechos.Timeout, total, null),
            DesfechoDoRepasse.CanceladaAntesDoEnvio => new Medida(envio, null, Desfechos.CancelledBeforeSend, total, null),
            _ => new Medida(envio, null, Desfechos.ConnectionFailure, total, null),
        };
    }
}
