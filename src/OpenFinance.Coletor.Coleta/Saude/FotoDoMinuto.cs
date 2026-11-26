using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Coleta.Saude;

/// <summary>
/// A cada minuto, no papel <c>coleta</c>: quem ganhar a trava do minuto que terminou grava a foto e confere os alertas
/// (RN83, RN89, research R4). Acorda alguns segundos depois da virada, para as contagens do minuto já estarem no ponto
/// comum. Uma falha só perde aquele minuto.
/// </summary>
public sealed partial class FotoDoMinuto(
    PainelDeSaude painel,
    IFotosDeSaude fotos,
    IAlertas alertas,
    IdentidadeDaInstancia instancia,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger<FotoDoMinuto> log) : BackgroundService
{
    /// <summary>A folga depois da virada do minuto.</summary>
    public static readonly TimeSpan Folga = TimeSpan.FromSeconds(10);

    /// <summary>Grava a foto e confere os alertas do minuto, se ganhar a trava. Devolve se gravou.</summary>
    public async Task<bool> RodarAsync(DateTimeOffset minuto, CancellationToken cancellationToken)
    {
        if (!await fotos.PegarMinutoAsync(minuto, instancia.Nome, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var foto = await painel.MontarFotoAsync(minuto, cancellationToken).ConfigureAwait(false);
        await fotos.GravarAsync(foto, cancellationToken).ConfigureAwait(false);
        metricas.FotoGravada();

        var desejados = await painel.AvaliarAlertasAsync(minuto, cancellationToken).ConfigureAwait(false);
        var mudancas = await alertas.AplicarAsync(desejados, relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        foreach (var alerta in mudancas.Abertos)
        {
            metricas.Alerta(alerta.Tipo, alerta.Nivel, EstadosDoAlerta.Aberto);
            AlertaAberto(log, alerta.Tipo, alerta.Nivel, alerta.Transmissora ?? "-", alerta.Detalhe);
        }

        foreach (var alerta in mudancas.Resolvidos)
        {
            metricas.Alerta(alerta.Tipo, alerta.Nivel, EstadosDoAlerta.Resolvido);
            AlertaResolvido(log, alerta.Tipo, alerta.Nivel, alerta.Transmissora ?? "-");
        }

        return true;
    }

    /// <summary>Quanto esperar a partir de <paramref name="agora"/> até a próxima virada mais a folga.</summary>
    public static TimeSpan AteAProxima(DateTimeOffset agora)
    {
        var proxima = JanelaDaSerie.Minuto(agora).AddMinutes(1) + Folga;
        return proxima - agora;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(AteAProxima(relogio.GetUtcNow()), relogio, stoppingToken).ConfigureAwait(false);
                await RodarAsync(JanelaDaSerie.Minuto(relogio.GetUtcNow()).AddMinutes(-1), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A foto não derruba o processo: aquele minuto fica sem foto, e o seguinte tenta de novo.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                FotoFalhou(log, erro.GetType().Name, erro);
            }
        }
    }

    [LoggerMessage(EventId = 4100, EventName = "Saude.AlertaAberto", Level = LogLevel.Warning, Message = "Alerta aberto: {Tipo} ({Nivel}), transmissora {Transmissora}: {Detalhe}")]
    private static partial void AlertaAberto(ILogger logger, string tipo, string nivel, string transmissora, string detalhe);

    [LoggerMessage(EventId = 4101, EventName = "Saude.AlertaResolvido", Level = LogLevel.Information, Message = "Alerta resolvido: {Tipo} ({Nivel}), transmissora {Transmissora}")]
    private static partial void AlertaResolvido(ILogger logger, string tipo, string nivel, string transmissora);

    [LoggerMessage(EventId = 4102, EventName = "Saude.FotoFalhou", Level = LogLevel.Error, Message = "A foto do minuto falhou ({Tipo})")]
    private static partial void FotoFalhou(ILogger logger, string tipo, Exception erro);
}
