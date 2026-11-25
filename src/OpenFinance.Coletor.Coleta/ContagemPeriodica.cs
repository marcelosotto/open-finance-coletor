using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Fluxos;

namespace OpenFinance.Coletor.Coleta;

/// <summary>
/// A cada 60 s, conta os consentimentos por estado e os fluxos vencidos por transmissora, para as métricas
/// <c>coletor.consentimentos.por_estado</c> e <c>coletor.fluxos.vencidos</c> (FR-022). Cada instância conta: a
/// agregação é barata e assim todas exportam o mesmo valor.
/// </summary>
public sealed partial class ContagemPeriodica(
    IBaseDeConsentimentos baseDeConsentimentos,
    IRepositorioDeFluxos fluxos,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger<ContagemPeriodica> log) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(60);

    public async Task ContarAsync(CancellationToken cancellationToken)
    {
        var porEstado = await baseDeConsentimentos.ContarPorEstadoAsync(cancellationToken).ConfigureAwait(false);
        var vencidos = await fluxos.VencidosPorTransmissoraAsync(relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        metricas.Contagem(porEstado, vencidos);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ContarAsync(stoppingToken).ConfigureAwait(false);
                await Task.Delay(Intervalo, relogio, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A contagem não derruba o processo: alerta e conta de novo no ciclo seguinte.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                ContagemFalhou(log, erro.GetType().Name, erro);
                await Task.Delay(Intervalo, relogio, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(EventId = 4080, EventName = "Coleta.ContagemFalhou", Level = LogLevel.Error, Message = "A contagem periódica falhou ({Tipo})")]
    private static partial void ContagemFalhou(ILogger logger, string tipo, Exception erro);
}
