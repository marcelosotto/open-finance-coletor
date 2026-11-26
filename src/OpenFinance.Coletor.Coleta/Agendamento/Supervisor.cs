using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Agendamento;

namespace OpenFinance.Coletor.Coleta.Agendamento;

/// <summary>
/// Abre um laço por transmissora com fluxos, inclusive as que aparecem com a instância no ar (FR-015, RN22). Sem
/// uma <see cref="IExecucaoDeFluxo"/> registrada, o agendador não sobe: a execução real é da spec 005 (FR-021).
/// </summary>
public sealed partial class Supervisor(
    IRepositorioDeFluxos fluxos,
    IExecucaoDeFluxo? execucao,
    RegrasDoAgendamento regras,
    IdentidadeDaInstancia instancia,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILoggerFactory logs,
    ConfiguracaoViva? viva = null) : BackgroundService
{
    private readonly Dictionary<string, Task> _lacos = new(StringComparer.Ordinal);
    private readonly ILogger _log = logs.CreateLogger<Supervisor>();

    /// <summary>As transmissoras com laço aberto nesta instância.</summary>
    public IReadOnlyCollection<string> Transmissoras => [.. _lacos.Keys];

    /// <summary>Abre os laços das transmissoras novas. Devolve quantos abriu; -1 sem execução registrada.</summary>
    public async Task<int> SupervisionarAsync(CancellationToken cancellationToken)
    {
        if (execucao is null)
        {
            return -1;
        }

        var abertos = 0;
        foreach (var transmissora in await fluxos.TransmissorasComFluxoAsync(cancellationToken).ConfigureAwait(false))
        {
            if (_lacos.ContainsKey(transmissora))
            {
                continue;
            }

            var laco = new LacoDaTransmissora(transmissora, fluxos, execucao, regras, instancia, metricas, relogio, logs.CreateLogger<LacoDaTransmissora>(), viva: viva);
            _lacos[transmissora] = Task.Run(() => laco.RodarAsync(cancellationToken), CancellationToken.None);
            abertos++;
            LacoAberto(_log, transmissora);
        }

        return abertos;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (execucao is null)
        {
            SemExecucao(_log);
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SupervisionarAsync(stoppingToken).ConfigureAwait(false);
                await Task.Delay(regras.Supervisao, relogio, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // A supervisão não derruba o processo: alerta e olha de novo no ciclo seguinte.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                SupervisaoFalhou(_log, erro.GetType().Name, erro);
                await Task.Delay(regras.Supervisao, relogio, stoppingToken).ConfigureAwait(false);
            }
        }

        await Task.WhenAll(_lacos.Values).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 4070, EventName = "Agendamento.LacoAberto", Level = LogLevel.Information, Message = "Laço aberto para a transmissora {Transmissora}")]
    private static partial void LacoAberto(ILogger logger, string transmissora);

    [LoggerMessage(EventId = 4071, EventName = "Agendamento.SemExecucao", Level = LogLevel.Warning, Message = "Nenhuma execução de fluxo registrada: o agendador não sobe (a execução real é da spec 005)")]
    private static partial void SemExecucao(ILogger logger);

    [LoggerMessage(EventId = 4072, EventName = "Agendamento.SupervisaoFalhou", Level = LogLevel.Error, Message = "A supervisão dos laços falhou ({Tipo})")]
    private static partial void SupervisaoFalhou(ILogger logger, string tipo, Exception erro);
}
