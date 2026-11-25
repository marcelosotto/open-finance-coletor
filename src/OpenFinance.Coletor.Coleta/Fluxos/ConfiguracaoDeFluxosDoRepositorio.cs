using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Fluxos;

/// <summary>
/// A configuração de fluxos em vigor, lida do MongoDB (UC12, RNF12, research R6). Na subida, grava a seção
/// <c>Coletor:Fluxos</c> como versão 1 quando ainda não há nenhuma; depois relê a cada intervalo e aplica a versão
/// nova. Uma versão inválida é recusada com log, e a anterior continua. Com o MongoDB fora do ar, a última lida vale.
/// </summary>
public sealed partial class ConfiguracaoDeFluxosDoRepositorio(
    IRepositorioDaConfiguracao repositorio,
    ConfiguracaoDeFluxos inicial,
    TimeSpan releitura,
    ICatalogo catalogo,
    double tetoDaColeta,
    TimeProvider relogio,
    ILogger<ConfiguracaoDeFluxosDoRepositorio> log) : BackgroundService, IConfiguracaoDeFluxosAtual
{
    private readonly ConfiguracaoDeFluxos _inicial = inicial ?? throw new ArgumentNullException(nameof(inicial));
    private ConfiguracaoDeFluxos _atual = inicial;
    private long _versao;

    public ConfiguracaoDeFluxos Atual => Volatile.Read(ref _atual);

    /// <summary>A versão em vigor nesta instância; 0 antes da primeira leitura.</summary>
    public long Versao => Interlocked.Read(ref _versao);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await AtualizarAsync(semear: true, cancellationToken).ConfigureAwait(false);
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lê a seção e aplica a versão nova. Com <paramref name="semear"/>, grava a versão 1 quando falta.</summary>
    public async Task AtualizarAsync(bool semear, CancellationToken cancellationToken)
    {
        try
        {
            var lida = await repositorio.LerAsync(cancellationToken).ConfigureAwait(false);
            if (lida is null && semear)
            {
                await repositorio.SemearAsync(_inicial, relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                lida = await repositorio.LerAsync(cancellationToken).ConfigureAwait(false);
            }

            if (lida is null || lida.Versao <= Versao)
            {
                return;
            }

            Interlocked.Exchange(ref _versao, lida.Versao);
            if (ValidacaoDosFluxos.Validar(lida.Valor, catalogo, tetoDaColeta) is { Count: > 0 } falhas)
            {
                Recusada(log, lida.Versao, string.Join(" ", falhas));
                return;
            }

            Volatile.Write(ref _atual, lida.Valor);
            Aplicada(log, lida.Versao);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // O MongoDB fora do ar não para a coleta: a última configuração lida continua valendo.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            LeituraFalhou(log, erro.GetType().Name, erro);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(releitura, relogio, stoppingToken).ConfigureAwait(false);
                await AtualizarAsync(semear: true, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    [LoggerMessage(EventId = 4053, EventName = "Fluxos.ConfiguracaoAplicada", Level = LogLevel.Information, Message = "Configuração de fluxos na versão {Versao} em vigor nesta instância")]
    private static partial void Aplicada(ILogger logger, long versao);

    [LoggerMessage(EventId = 4052, EventName = "Fluxos.ConfiguracaoRecusada", Level = LogLevel.Error, Message = "Configuração de fluxos na versão {Versao} recusada: {Motivo}. A anterior continua valendo")]
    private static partial void Recusada(ILogger logger, long versao, string motivo);

    [LoggerMessage(EventId = 4054, EventName = "Fluxos.LeituraDaConfiguracaoFalhou", Level = LogLevel.Warning, Message = "A leitura da configuração de fluxos falhou ({Tipo}); a última lida continua valendo")]
    private static partial void LeituraFalhou(ILogger logger, string tipo, Exception erro);
}
