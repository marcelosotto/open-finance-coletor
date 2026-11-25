using System.Diagnostics.Metrics;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Captura.Gateway.Dominio;

namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>
/// Os registros esperando o processamento (research R4). O caminho da chamada só faz <c>TryWrite</c>: com a
/// fila cheia, a medição vai para o descarte <c>fila_cheia</c>, contado e alertado, e a resposta não muda.
/// </summary>
public sealed partial class FilaDeCaptura
{
    private static readonly TimeSpan IntervaloDoAlerta = TimeSpan.FromSeconds(10);

    private readonly Channel<RegistroDeCaptura> _canal;
    private readonly MetricasDoEnvio _metricasDoEnvio;
    private readonly MetricasDoGateway _metricas;
    private readonly TimeProvider _relogio;
    private readonly ILogger<FilaDeCaptura> _log;
    private long _descartesNoPeriodo;
    private long _ultimoAlerta = long.MinValue;

    public FilaDeCaptura(OpcoesDoGateway opcoes, MetricasDoEnvio metricasDoEnvio, MetricasDoGateway metricas, TimeProvider relogio, ILogger<FilaDeCaptura> log)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(metricas);
        _canal = Channel.CreateBounded<RegistroDeCaptura>(new BoundedChannelOptions(opcoes.LimiteDaFila)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = opcoes.Processadores == 1,
            SingleWriter = false,
        });
        _metricasDoEnvio = metricasDoEnvio;
        _metricas = metricas;
        _relogio = relogio;
        _log = log;
        metricas.ObservarFila(() => new Measurement<long>(_canal.Reader.Count));
    }

    public ChannelReader<RegistroDeCaptura> Leitor => _canal.Reader;

    public int Tamanho => _canal.Reader.Count;

    /// <summary>Nunca espera nem lança exceção. Falso quando o registro foi para o descarte.</summary>
    public bool TentarGravar(RegistroDeCaptura registro)
    {
        if (_canal.Writer.TryWrite(registro))
        {
            return true;
        }

        _metricasDoEnvio.Descartados(Destino.ValidadorPcm, MotivoDeDescarte.FilaCheia, 1);
        _metricas.Descarte(MotivoDeDescarte.FilaCheia);
        var periodo = Interlocked.Increment(ref _descartesNoPeriodo);
        var agora = _relogio.GetTimestamp();
        var ultimo = Interlocked.Read(ref _ultimoAlerta);
        if ((ultimo == long.MinValue || _relogio.GetElapsedTime(ultimo, agora) >= IntervaloDoAlerta)
            && Interlocked.CompareExchange(ref _ultimoAlerta, agora, ultimo) == ultimo)
        {
            Interlocked.Add(ref _descartesNoPeriodo, -periodo);
            FilaCheia(_log, periodo);
        }

        return false;
    }

    /// <summary>Para de aceitar registros; os leitores terminam o que já está na fila.</summary>
    public void Fechar() => _canal.Writer.TryComplete();

    [LoggerMessage(EventId = 3001, EventName = "Envio.Descarte", Level = LogLevel.Error, Message = "{Quantidade} medições descartadas: fila de registros do gateway cheia (fila_cheia)")]
    private static partial void FilaCheia(ILogger logger, long quantidade);
}
