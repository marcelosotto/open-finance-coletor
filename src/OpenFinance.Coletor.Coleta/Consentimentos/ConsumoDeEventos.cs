using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OpenFinance.Coletor.Coleta.Consentimentos;

/// <summary>
/// Consome os eventos de consentimento (FR-001). O evento só é concluído depois de gravado: se a gravação falha,
/// o mesmo evento é tentado de novo, com espera crescente, sem pular para o seguinte. A fonte fora do ar é
/// contada, alertada e reaberta.
/// </summary>
public sealed partial class ConsumoDeEventos(
    IFonteDeEventosDeConsentimento fonte,
    ProcessadorDeConsentimento processador,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger<ConsumoDeEventos> log) : BackgroundService
{
    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tentativa = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var evento in fonte.LerAsync(stoppingToken).ConfigureAwait(false))
                {
                    await ProcessarAteGravarAsync(evento, stoppingToken).ConfigureAwait(false);
                    tentativa = 0;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Uma falha da fonte não derruba o consumo: conta, alerta e reabre.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                metricas.FalhaDoConsumo();
                FonteFalhou(log, erro.GetType().Name, erro);
                await EsperarAsync(++tentativa, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessarAteGravarAsync(EventoRecebido evento, CancellationToken cancellationToken)
    {
        var tentativa = 0;
        while (true)
        {
            try
            {
                await processador.ProcessarEventoAsync(evento.Evento, cancellationToken).ConfigureAwait(false);
                await evento.Concluir().ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // A gravação falhou: o evento não é concluído e é tentado de novo.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                metricas.FalhaDoConsumo();
                GravacaoFalhou(log, erro.GetType().Name, erro);
                await EsperarAsync(++tentativa, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private Task EsperarAsync(int tentativa, CancellationToken cancellationToken)
    {
        var segundos = Math.Min(EsperaMaxima.TotalSeconds, Math.Pow(2, Math.Min(tentativa, 10) - 1));
        return Task.Delay(TimeSpan.FromSeconds(segundos), relogio, cancellationToken);
    }

    [LoggerMessage(EventId = 4010, EventName = "Consentimentos.FonteFalhou", Level = LogLevel.Error, Message = "A leitura dos eventos de consentimento falhou ({Tipo}); reabrindo")]
    private static partial void FonteFalhou(ILogger logger, string tipo, Exception erro);

    [LoggerMessage(EventId = 4011, EventName = "Consentimentos.GravacaoFalhou", Level = LogLevel.Error, Message = "A gravação de um evento de consentimento falhou ({Tipo}); o evento será tentado de novo")]
    private static partial void GravacaoFalhou(ILogger logger, string tipo, Exception erro);
}
