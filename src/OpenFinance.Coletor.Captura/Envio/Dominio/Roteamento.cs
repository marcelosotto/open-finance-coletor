using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Captura.Envio.Dominio;

/// <summary>
/// O destino de cada tipo de evento (FR-007, RN60): <c>chamada.capturada</c> vai ao Validador PCM;
/// <c>resposta.capturada</c> e <c>paginacao.concluida</c>, ao Validador MQD.
/// </summary>
public static class Roteamento
{
    public static Destino DestinoDe(string eventType) => eventType switch
    {
        TiposDeEvento.ChamadaCapturada => Destino.ValidadorPcm,
        TiposDeEvento.RespostaCapturada or TiposDeEvento.PaginacaoConcluida => Destino.ValidadorMqd,
        _ => throw new ArgumentException($"eventType sem destino: {eventType}.", nameof(eventType)),
    };
}
