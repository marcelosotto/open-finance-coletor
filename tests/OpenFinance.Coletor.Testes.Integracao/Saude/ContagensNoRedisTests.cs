using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Infra.Saude;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Testes.Integracao.Saude;

/// <summary>As contagens por minuto no Redis e o despejo do ouvinte (FR-004, FR-005, T012).</summary>
public sealed class ContagensNoRedisTests(ContainersFixture containers) : IAsyncLifetime
{
    // Um ano próprio para cada execução, para os minutos não colidirem com outro teste no mesmo Redis.
    private readonly DateTimeOffset _minuto = new(2030 + Random.Shared.Next(0, 5000), 1, 1, 9, 0, 0, TimeSpan.Zero);
    private ConnectionMultiplexer _redis = null!;

    public async ValueTask InitializeAsync() => _redis = await ConnectionMultiplexer.ConnectAsync(containers.ConexaoDoRedis);

    public async ValueTask DisposeAsync() => await _redis.DisposeAsync();

    [Fact]
    public async Task Os_desfechos_vao_tambem_para_a_hora_e_as_outras_chaves_nao()
    {
        var contagens = new ContagensRedis(_redis);
        const string desfecho = "desfechos|delta|contas|transacoes|/x|falha_transitoria|500";

        await contagens.GravarAsync(new Dictionary<ChaveDoMinuto, long>
        {
            [new ChaveDoMinuto(_minuto, desfecho)] = 4,
            [new ChaveDoMinuto(_minuto.AddMinutes(5), desfecho)] = 6,
            [new ChaveDoMinuto(_minuto.AddHours(1), desfecho)] = 1,
            [new ChaveDoMinuto(_minuto, "coletas|delta")] = 10,
        });

        var horas = await contagens.PorHoraAsync(_minuto.AddMinutes(30), _minuto.AddHours(2), CancellationToken.None);
        var minutos = await contagens.PorMinutoAsync(_minuto, _minuto.AddMinutes(6), CancellationToken.None);

        Assert.Equal([_minuto, _minuto.AddHours(1)], horas.Select(h => h.Inicio));
        Assert.Equal(10, horas[0].Contagens.Valor(desfecho));
        Assert.Equal(0, horas[0].Contagens.Valor("coletas|delta"));
        Assert.Equal(1, horas[1].Contagens.Valor(desfecho));
        Assert.Equal(6, minutos.Count);
        Assert.Equal(4, minutos[0].Contagens.Valor(desfecho));
        Assert.Equal(6, minutos[5].Contagens.Valor(desfecho));
        var ttl = await _redis.GetDatabase().KeyTimeToLiveAsync(ContagensRedis.ChaveDaHora(_minuto));
        Assert.InRange(ttl!.Value, TimeSpan.FromHours(48), TimeSpan.FromHours(49));
    }

    [Fact]
    public async Task Grava_por_minuto_com_expiracao_e_soma_o_intervalo()
    {
        var contagens = new ContagensRedis(_redis);

        await contagens.GravarAsync(new Dictionary<ChaveDoMinuto, long>
        {
            [new ChaveDoMinuto(_minuto, "coletas|lento")] = 2,
            [new ChaveDoMinuto(_minuto.AddMinutes(1), "coletas|lento")] = 3,
            [new ChaveDoMinuto(_minuto.AddMinutes(2), "coletas|lento")] = 100,
        });
        await contagens.GravarAsync(new Dictionary<ChaveDoMinuto, long> { [new ChaveDoMinuto(_minuto, "coletas|lento")] = 1 });
        await contagens.GravarAsync(new Dictionary<ChaveDoMinuto, long>());

        var somadas = await contagens.SomarAsync(_minuto.AddSeconds(30), _minuto.AddMinutes(2), CancellationToken.None);

        Assert.Equal(6, somadas.Valor("coletas|lento"));
        var ttl = await _redis.GetDatabase().KeyTimeToLiveAsync(ContagensRedis.Chave(_minuto));
        Assert.InRange(ttl!.Value, TimeSpan.FromMinutes(119), TimeSpan.FromHours(2));
    }

    [Fact]
    public async Task O_despejo_leva_as_medidas_do_ouvinte_e_guarda_quando_o_redis_falha()
    {
        var relogio = new FakeTimeProvider(_minuto.AddSeconds(10));
        using var ouvinte = new OuvinteDasMetricas(relogio);
        var chave = new ChaveDoMinuto(_minuto, "base|" + Guid.NewGuid().ToString("N"));
        var antiga = new ChaveDoMinuto(_minuto.AddHours(-3), "base|antiga");
        ouvinte.Devolver(new Dictionary<ChaveDoMinuto, long> { [chave] = 4, [antiga] = 1 });

        await using var quebrado = await ConnectionMultiplexer.ConnectAsync(new ConfigurationOptions { EndPoints = { "127.0.0.1:1" }, AbortOnConnectFail = false, ConnectTimeout = 200, SyncTimeout = 200, AsyncTimeout = 200 });
        var falho = new DespejoDasContagens(ouvinte, new ContagensRedis(quebrado), TimeSpan.FromSeconds(5), relogio, NullLogger<DespejoDasContagens>.Instance);
        await falho.DespejarAsync();
        var guardadas = ouvinte.Retirar();
        Assert.Equal(4, guardadas[chave]);
        Assert.False(guardadas.ContainsKey(antiga));
        ouvinte.Devolver(guardadas);

        using var despejo = new DespejoDasContagens(ouvinte, new ContagensRedis(_redis), TimeSpan.FromSeconds(5), relogio, NullLogger<DespejoDasContagens>.Instance);
        await despejo.StartAsync(CancellationToken.None);
        relogio.Advance(TimeSpan.FromSeconds(5));
        await despejo.StopAsync(CancellationToken.None);

        var somadas = await new ContagensRedis(_redis).SomarAsync(_minuto, _minuto.AddMinutes(1), CancellationToken.None);
        Assert.Equal(4, somadas.Valor(chave.Chave));
        Assert.Empty((await new ContagensVazias().SomarAsync(_minuto, _minuto, CancellationToken.None)).Valores);
    }
}
