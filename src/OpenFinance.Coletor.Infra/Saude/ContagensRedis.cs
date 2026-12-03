using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Saude;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Infra.Saude;

/// <summary>
/// As contagens por minuto no Redis: um hash por minuto (<c>saude:{aaaaMMddHHmm}</c>), somado com <c>HINCRBY</c> e com
/// expiração de 2 h (research R1, data model).
/// </summary>
public sealed class ContagensRedis(IConnectionMultiplexer redis) : IContagensDaSaude
{
    public static readonly TimeSpan Expiracao = TimeSpan.FromHours(2);

    public static string Chave(DateTimeOffset minuto) =>
        "saude:" + minuto.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);

    /// <summary>Soma as contagens em lote, minuto a minuto.</summary>
    public async Task GravarAsync(IReadOnlyDictionary<ChaveDoMinuto, long> somas)
    {
        ArgumentNullException.ThrowIfNull(somas);
        if (somas.Count == 0)
        {
            return;
        }

        var banco = redis.GetDatabase();
        var lote = banco.CreateBatch();
        var tarefas = new List<Task>();
        foreach (var minuto in somas.GroupBy(s => s.Key.Minuto))
        {
            var chave = Chave(minuto.Key);
            tarefas.AddRange(minuto.Select(s => lote.HashIncrementAsync(chave, s.Key.Chave, s.Value)));
            tarefas.Add(lote.KeyExpireAsync(chave, Expiracao));
        }

        lote.Execute();
        await Task.WhenAll(tarefas).ConfigureAwait(false);
    }

    public async Task<ContagensSomadas> SomarAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var banco = redis.GetDatabase();
        var lote = banco.CreateBatch();
        var leituras = new List<Task<HashEntry[]>>();
        for (var minuto = Minuto(de); minuto < ate; minuto = minuto.AddMinutes(1))
        {
            leituras.Add(lote.HashGetAllAsync(Chave(minuto)));
        }

        lote.Execute();
        var somas = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var entrada in (await Task.WhenAll(leituras).WaitAsync(cancellationToken).ConfigureAwait(false)).SelectMany(h => h))
        {
            somas[entrada.Name!] = somas.GetValueOrDefault(entrada.Name!) + (long)entrada.Value;
        }

        return new ContagensSomadas(somas);
    }

    private static DateTimeOffset Minuto(DateTimeOffset em) => new(em.UtcTicks - (em.UtcTicks % TimeSpan.TicksPerMinute), TimeSpan.Zero);
}

/// <summary>Sem Redis (a ferramenta sem conexão): as contagens saem zeradas.</summary>
public sealed class ContagensVazias : IContagensDaSaude
{
    public Task<ContagensSomadas> SomarAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) => Task.FromResult(ContagensSomadas.Vazias);
}

/// <summary>
/// Leva as somas do ouvinte ao Redis a cada intervalo (padrão 5 s) e uma última vez ao parar. Com o Redis fora, as
/// somas voltam para o ouvinte até 2 h; depois disso não servem mais e são descartadas (FR-005).
/// </summary>
public sealed partial class DespejoDasContagens(
    OuvinteDasMetricas ouvinte,
    ContagensRedis contagens,
    TimeSpan intervalo,
    TimeProvider relogio,
    ILogger<DespejoDasContagens> log) : BackgroundService
{
    public async Task DespejarAsync()
    {
        var somas = ouvinte.Retirar();
        try
        {
            await contagens.GravarAsync(somas).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A saúde não derruba nada: guarda para a próxima ou descarta o que já expirou.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            var limite = relogio.GetUtcNow() - ContagensRedis.Expiracao;
            var validas = somas.Where(s => s.Key.Minuto > limite).ToDictionary(s => s.Key, s => s.Value);
            ouvinte.Devolver(validas);
            ContagemAdiada(log, erro.GetType().Name, somas.Count - validas.Count);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await DespejarAsync().ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(intervalo, relogio, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await DespejarAsync().ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 4103, EventName = "Saude.ContagemAdiada", Level = LogLevel.Warning, Message = "As contagens da saúde não chegaram ao Redis ({Tipo}); ficam para o próximo despejo. Descartadas por expiração: {Descartadas}")]
    private static partial void ContagemAdiada(ILogger logger, string tipo, int descartadas);
}
