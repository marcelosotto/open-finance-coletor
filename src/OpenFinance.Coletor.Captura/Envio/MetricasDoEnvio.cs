using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>
/// Métricas do envio (research R11), no medidor <c>OpenFinance.Coletor.Envio</c>. Quem exporta é o
/// sistema que hospeda a biblioteca.
/// </summary>
public sealed class MetricasDoEnvio : IDisposable
{
    public const string NomeDoMedidor = "OpenFinance.Coletor.Envio";

    private readonly Meter _medidor;
    private readonly Counter<long> _aceitos;
    private readonly Counter<long> _descartes;
    private readonly Counter<long> _tentativas;
    private readonly Histogram<double> _atraso;
    private readonly bool _dono;
    private Func<IEnumerable<Measurement<long>>> _tamanhos = () => [];

    public MetricasDoEnvio(IMeterFactory? fabrica = null)
    {
        _dono = fabrica is null;
        _medidor = fabrica?.Create(NomeDoMedidor) ?? new Meter(NomeDoMedidor);
        _aceitos = _medidor.CreateCounter<long>("coletor.envio.aceitos", description: "Eventos aceitos pelo ingestor.");
        _descartes = _medidor.CreateCounter<long>("coletor.envio.descartes", description: "Eventos que não vão chegar, por destino e motivo (RN66).");
        _tentativas = _medidor.CreateCounter<long>("coletor.envio.tentativas", description: "Requisições ao ingestor, por resultado.");
        _atraso = _medidor.CreateHistogram<double>("coletor.envio.atraso", unit: "s", description: "Do producedAt ao aceite (RNF03).");
        _medidor.CreateObservableGauge("coletor.envio.buffer", () => _tamanhos(), description: "Eventos no buffer, por destino.");
    }

    public void Aceitos(Destino destino, string eventType, int quantidade) =>
        _aceitos.Add(quantidade, new KeyValuePair<string, object?>("destino", destino.Texto()), new KeyValuePair<string, object?>("event_type", eventType));

    public void Descartados(Destino destino, MotivoDeDescarte motivo, int quantidade) =>
        _descartes.Add(quantidade, new KeyValuePair<string, object?>("destino", destino.Texto()), new KeyValuePair<string, object?>("motivo", motivo.Texto()));

    public void Tentativa(Destino destino, string resultado) =>
        _tentativas.Add(1, new KeyValuePair<string, object?>("destino", destino.Texto()), new KeyValuePair<string, object?>("resultado", resultado));

    public void Atraso(Destino destino, TimeSpan atraso) =>
        _atraso.Record(Math.Max(0, atraso.TotalSeconds), new KeyValuePair<string, object?>("destino", destino.Texto()));

    /// <summary>De onde o medidor observável lê o tamanho do buffer.</summary>
    public void ObservarTamanho(Func<IEnumerable<Measurement<long>>> tamanhos) => _tamanhos = tamanhos;

    public void Dispose()
    {
        if (_dono)
        {
            _medidor.Dispose();
        }
    }
}

/// <summary>
/// Logs do envio. Os alertas desta spec são logs com <c>EventId</c> próprio e severidade (research R11).
/// A gravação na coleção de alertas fica para a spec 007.
/// </summary>
public static partial class LogDoEnvio
{
    [LoggerMessage(EventId = 2001, EventName = "Envio.Descarte", Level = LogLevel.Error,
        Message = "Alerta: {Quantidade} evento(s) de {Destino} descartado(s) por {Motivo}. Motivo do ingestor: {MotivoDoIngestor}")]
    public static partial void Descarte(ILogger logger, int quantidade, Destino destino, string motivo, string? motivoDoIngestor);

    [LoggerMessage(EventId = 2002, EventName = "Envio.Desistencia", Level = LogLevel.Critical,
        Message = "Alerta crítico: envio desistido depois do prazo para {Quantidade} evento(s) de {Destino}. Paginações afetadas: {Paginacoes}")]
    public static partial void Desistencia(ILogger logger, int quantidade, Destino destino, string paginacoes);

    [LoggerMessage(EventId = 2003, EventName = "Envio.CredencialRecusada", Level = LogLevel.Critical,
        Message = "Alerta crítico: o ingestor de {Destino} recusou a credencial (401). O envio pausa até {ProximoTeste}")]
    public static partial void CredencialRecusada(ILogger logger, Destino destino, DateTimeOffset proximoTeste);

    [LoggerMessage(EventId = 2004, EventName = "Envio.RespostaNaoEsperada", Level = LogLevel.Error,
        Message = "Erro no envio a {Destino}: {Erro}. Nova tentativa em {ProximaTentativa}")]
    public static partial void RespostaNaoEsperada(ILogger logger, Destino destino, string erro, DateTimeOffset proximaTentativa);

    [LoggerMessage(EventId = 2005, EventName = "Envio.Repeticao", Level = LogLevel.Warning,
        Message = "Ingestor de {Destino} indisponível ({Status}). Nova tentativa em {ProximaTentativa}")]
    public static partial void Repeticao(ILogger logger, Destino destino, string status, DateTimeOffset proximaTentativa);
}
