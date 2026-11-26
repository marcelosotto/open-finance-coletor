using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Infra.Saude;

/// <summary>
/// Em todos os papéis: grava o sinal de vida a cada 30 s e, no desligamento normal, a hora em que parou (RN80, FR-001,
/// FR-002). Cria os índices da saúde na primeira volta. Uma falha só loga e tenta na volta seguinte.
/// </summary>
public sealed partial class ServicoDoSinalDeVida(
    IInstancias instancias,
    IMongoDatabase banco,
    IdentidadeDaInstancia instancia,
    IReadOnlyList<string> papeis,
    Func<DateTimeOffset?> ultimoCiclo,
    TimeProvider relogio,
    ILogger<ServicoDoSinalDeVida> log) : BackgroundService
{
    /// <summary>O tempo máximo para gravar a parada no desligamento.</summary>
    public static readonly TimeSpan TempoDaParada = TimeSpan.FromSeconds(5);

    private readonly DateTimeOffset _iniciadaEm = relogio.GetUtcNow();
    private bool _indices;

    public static string Host => Environment.GetEnvironmentVariable("HOSTNAME") is { Length: > 0 } host ? host : Environment.MachineName;

    public async Task GravarAsync(CancellationToken cancellationToken)
    {
        if (!_indices)
        {
            await ColecoesDaSaude.CriarIndicesAsync(banco, cancellationToken).ConfigureAwait(false);
            _indices = true;
        }

        await instancias.GravarSinalAsync(
            new SinalDeVida(instancia.Nome, Host, papeis, _iniciadaEm, relogio.GetUtcNow(), ultimoCiclo()),
            cancellationToken).ConfigureAwait(false);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TempoDaParada);
        try
        {
            await instancias.MarcarParadaAsync(instancia.Nome, relogio.GetUtcNow(), limite.Token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Sem a parada gravada, a instância conta como parada depois de 2 minutos sem sinal.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            SinalFalhou(log, erro.GetType().Name, erro);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await GravarAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // O sinal não derruba o processo: tenta de novo na volta seguinte.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                SinalFalhou(log, erro.GetType().Name, erro);
            }

            try
            {
                await Task.Delay(Instancia.IntervaloDoSinal, relogio, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(EventId = 4104, EventName = "Saude.SinalFalhou", Level = LogLevel.Warning, Message = "O sinal de vida não foi gravado ({Tipo})")]
    private static partial void SinalFalhou(ILogger logger, string tipo, Exception erro);
}
