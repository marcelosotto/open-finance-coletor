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
public sealed class ContagensRedis(IConnectionMultiplexer redis) : IContagensDaSaude, IContagensDosErros
{
    public static readonly TimeSpan Expiracao = TimeSpan.FromHours(2);

    /// <summary>As contagens por hora do zoom dos erros ficam 49 h, para a evolução de 48 h mais a hora corrente (RN95).</summary>
    public static readonly TimeSpan ExpiracaoDaHora = TimeSpan.FromHours(49);

    public static string Chave(DateTimeOffset minuto) =>
        "saude:" + minuto.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);

    public static string ChaveDaHora(DateTimeOffset hora) =>
        "saude-hora:" + hora.UtcDateTime.ToString("yyyyMMddHH", CultureInfo.InvariantCulture);

    private static readonly string PrefixoDasHoras = ChavesDaSaude.Desfechos + ChavesDaSaude.Separador;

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

        foreach (var hora in somas.Where(s => s.Key.Chave.StartsWith(PrefixoDasHoras, StringComparison.Ordinal)).GroupBy(s => Hora(s.Key.Minuto)))
        {
            var chave = ChaveDaHora(hora.Key);
            tarefas.AddRange(hora.GroupBy(s => s.Key.Chave, StringComparer.Ordinal).Select(s => lote.HashIncrementAsync(chave, s.Key, s.Sum(v => v.Value))));
            tarefas.Add(lote.KeyExpireAsync(chave, ExpiracaoDaHora));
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

    public Task<IReadOnlyList<ContagemDoPeriodo>> PorMinutoAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) =>
        LerAsync(Minuto(de), ate, TimeSpan.FromMinutes(1), Chave, cancellationToken);

    public Task<IReadOnlyList<ContagemDoPeriodo>> PorHoraAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) =>
        LerAsync(Hora(de), ate, TimeSpan.FromHours(1), ChaveDaHora, cancellationToken);

    public static DateTimeOffset Hora(DateTimeOffset em) => new(em.UtcTicks - (em.UtcTicks % TimeSpan.TicksPerHour), TimeSpan.Zero);

    private async Task<IReadOnlyList<ContagemDoPeriodo>> LerAsync(
        DateTimeOffset inicio, DateTimeOffset ate, TimeSpan passo, Func<DateTimeOffset, string> chave, CancellationToken cancellationToken)
    {
        var banco = redis.GetDatabase();
        var lote = banco.CreateBatch();
        var leituras = new List<(DateTimeOffset Inicio, Task<HashEntry[]> Leitura)>();
        for (var periodo = inicio; periodo < ate; periodo += passo)
        {
            leituras.Add((periodo, lote.HashGetAllAsync(chave(periodo))));
        }

        lote.Execute();
        await Task.WhenAll(leituras.Select(l => l.Leitura)).WaitAsync(cancellationToken).ConfigureAwait(false);
        return leituras
            .Select(l => new ContagemDoPeriodo(l.Inicio, new ContagensSomadas(l.Leitura.Result.ToDictionary(e => e.Name.ToString(), e => (long)e.Value, StringComparer.Ordinal))))
            .ToList();
    }

    private static DateTimeOffset Minuto(DateTimeOffset em) => new(em.UtcTicks - (em.UtcTicks % TimeSpan.TicksPerMinute), TimeSpan.Zero);
}

/// <summary>Sem Redis (a ferramenta sem conexão): as contagens saem zeradas.</summary>
public sealed class ContagensVazias : IContagensDaSaude, IContagensDosErros
{
    public Task<ContagensSomadas> SomarAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) => Task.FromResult(ContagensSomadas.Vazias);

    public Task<IReadOnlyList<ContagemDoPeriodo>> PorMinutoAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ContagemDoPeriodo>>([]);

    public Task<IReadOnlyList<ContagemDoPeriodo>> PorHoraAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ContagemDoPeriodo>>([]);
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
