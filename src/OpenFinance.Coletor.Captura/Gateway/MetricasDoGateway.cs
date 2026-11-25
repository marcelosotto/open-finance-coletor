using System.Diagnostics.Metrics;
using OpenFinance.Coletor.Captura.Envio;

namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>O medidor <c>OpenFinance.Coletor.Gateway</c>, exportado pelo OpenTelemetry do processo.</summary>
public sealed class MetricasDoGateway : IDisposable
{
    public const string NomeDoMedidor = "OpenFinance.Coletor.Gateway";

    private readonly Meter _medidor;
    private readonly Counter<long> _chamadas;
    private readonly Counter<long> _falhas;
    private readonly Counter<long> _descartes;
    private Func<Measurement<long>> _fila = () => new Measurement<long>(0);

    public MetricasDoGateway(IMeterFactory? fabrica = null)
    {
        _medidor = fabrica?.Create(NomeDoMedidor) ?? new Meter(NomeDoMedidor);
        _chamadas = _medidor.CreateCounter<long>("coletor.gateway.chamadas", description: "Chamadas repassadas ao proxy, por resultado");
        _falhas = _medidor.CreateCounter<long>("coletor.gateway.falhas_na_medicao", description: "Falhas da medição, que não mudaram a resposta");
        _descartes = _medidor.CreateCounter<long>("coletor.gateway.descartes", description: "Medições descartadas, por motivo");
        _medidor.CreateObservableGauge("coletor.gateway.fila", () => _fila(), description: "Registros esperando o processamento");
    }

    /// <summary><paramref name="resultado"/>: o status do proxy, <c>timeout</c> ou <c>rede</c>.</summary>
    public void Chamada(string resultado) => _chamadas.Add(1, new KeyValuePair<string, object?>("resultado", resultado));

    public void FalhaNaMedicao(string etapa) => _falhas.Add(1, new KeyValuePair<string, object?>("etapa", etapa));

    public void Descarte(MotivoDeDescarte motivo) => _descartes.Add(1, new KeyValuePair<string, object?>("motivo", motivo.Texto()));

    public void ObservarFila(Func<Measurement<long>> fila) => _fila = fila;

    public void Dispose() => _medidor.Dispose();
}
