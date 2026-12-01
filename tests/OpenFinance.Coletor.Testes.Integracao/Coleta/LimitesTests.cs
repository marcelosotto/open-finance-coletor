using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Captura.Cota;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>O TPM e a cota no Redis, com várias instâncias, e o token OAuth2 do proxy (T009, T016, T019, SC-001, SC-002).</summary>
public sealed class LimitesTests(ContainersFixture containers) : IAsyncLifetime
{
    private ConnectionMultiplexer _redis = null!;
    private readonly Medidas _medidas = new();

    public async ValueTask InitializeAsync() => _redis = await ConnectionMultiplexer.ConnectAsync(containers.ConexaoDoRedis);

    public async ValueTask DisposeAsync()
    {
        await _redis.DisposeAsync();
        _medidas.Dispose();
    }

    private static string Nova() => Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Tres_instancias_param_na_fracao_do_tpm_no_mesmo_minuto()
    {
        var relogio = new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, 10, 25, 0, TimeSpan.Zero));
        using var metricas = new MetricasDaColeta(_medidas.Fabrica);
        var opcoes = new OpcoesDaColetaAtiva();
        var instancias = Enumerable.Range(0, 3).Select(_ => new LimiteDeTrafegoRedis(_redis, opcoes, metricas, relogio)).ToList();
        var transmissora = Nova();
        using var parar = new CancellationTokenSource();

        var fichas = 0;
        var pedidos = Enumerable.Range(0, 1_000).Select(i => Task.Run(async () =>
        {
            await instancias[i % 3].PegarFichaAsync(transmissora, "/accounts", 1_000, parar.Token);
            Interlocked.Increment(ref fichas);
        })).ToList();
        // Espera os 100 que ficaram sem ficha e também o total dos 900 que ganharam: com a máquina ocupada, uma tarefa pode
        // ter a ficha e ainda não ter somado. Depois, um intervalo curto para pegar uma ficha a mais, se houver.
        var prazo = DateTime.UtcNow.AddSeconds(20);
        while ((_medidas.Soma("coletor.coleta.esperas_de_ficha") < 100 || Volatile.Read(ref fichas) < 900) && DateTime.UtcNow < prazo)
        {
            await Task.Delay(20);
        }

        await Task.Delay(100);
        Assert.Equal(900, Volatile.Read(ref fichas));

        // Outro endpoint não divide a ficha (RN30), e o minuto cheio seguinte libera o resto (RN32).
        await instancias[0].PegarFichaAsync(transmissora, "/accounts/{accountId}", 1_000, CancellationToken.None);
        relogio.Advance(TimeSpan.FromMinutes(1));
        await Task.WhenAll(pedidos).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(1_000, fichas);
    }

    [Fact]
    public async Task O_freio_do_529_reduz_o_teto_e_expira()
    {
        var relogio = new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, 10, 25, 0, TimeSpan.Zero));
        using var metricas = new MetricasDaColeta(_medidas.Fabrica);
        var opcoes = new OpcoesDaColetaAtiva { Freio = { Fator = 0.5, Duracao = TimeSpan.FromSeconds(1) } };
        var limite = new LimiteDeTrafegoRedis(_redis, opcoes, metricas, relogio);
        var transmissora = Nova();

        await limite.FrearAsync(transmissora, CancellationToken.None);
        for (var i = 0; i < 5; i++)
        {
            await limite.PegarFichaAsync(transmissora, "/a", 12, CancellationToken.None);
        }

        // 12 × 90% × 50% = 5 por minuto.
        var sexta = limite.PegarFichaAsync(transmissora, "/a", 12, CancellationToken.None).AsTask();
        await Task.Delay(200);
        Assert.False(sexta.IsCompleted);
        Assert.True(await _redis.GetDatabase().KeyExistsAsync($"freio:{transmissora}"));
        relogio.Advance(TimeSpan.FromMinutes(1));
        await sexta.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(1_200);
        Assert.False(await _redis.GetDatabase().KeyExistsAsync($"freio:{transmissora}"));
    }

    [Fact]
    public async Task A_cota_respeita_os_tetos_de_20_e_70_por_cento()
    {
        var cota = new CotaRedis(_redis, new OpcoesDaColetaAtiva());
        var chave = new ChaveDaCota(Nova(), "/e", "o", "c", "202611");

        for (var i = 0; i < 6; i++)
        {
            Assert.True(await cota.ReservarAsync(chave, 30, CancellationToken.None));
            await cota.ConfirmarAsync(chave, CancellationToken.None);
        }

        Assert.False(await cota.ReservarAsync(chave, 30, CancellationToken.None));
        Assert.Equal((6, 0, 0), await cota.LerAsync(chave));

        var outra = chave with { Objeto = "o2" };
        await cota.ReservarAsync(outra, 30, CancellationToken.None);
        await cota.ConfirmarAsync(outra, CancellationToken.None);
        await cota.ReservarAsync(outra, 30, CancellationToken.None);
        await cota.ConfirmarAsync(outra, CancellationToken.None);
        for (var i = 0; i < 19; i++)
        {
            await cota.ContarAsync(outra, CancellationToken.None);
        }

        Assert.False(await cota.ReservarAsync(outra, 30, CancellationToken.None));
        Assert.Equal((2, 19, 0), await cota.LerAsync(outra));
    }

    [Fact]
    public async Task A_reserva_concorrente_nunca_passa_do_teto_e_a_devolucao_libera()
    {
        var cota = new CotaRedis(_redis, new OpcoesDaColetaAtiva());
        var chave = new ChaveDaCota(Nova(), "/e", "o", "c", "202611");

        var resultados = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => cota.ReservarAsync(chave, 30, CancellationToken.None).AsTask())));

        Assert.Equal(6, resultados.Count(r => r));
        Assert.Equal((0, 0, 6), await cota.LerAsync(chave));
        await cota.DevolverAsync(chave, CancellationToken.None);
        Assert.True(await cota.ReservarAsync(chave, 30, CancellationToken.None));
        Assert.True(await _redis.GetDatabase().KeyTimeToLiveAsync(CotaRedis.Chave(chave)) > TimeSpan.FromDays(39));
    }

    [Fact]
    public async Task O_token_oauth2_e_reutilizado_renovado_pelo_refresh_e_trocado_no_401()
    {
        await using var emissor = await EmissorDeTokenFalso.IniciarAsync();
        emissor.ValidadeEmSegundos = 100;
        var relogio = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var opcoes = new OpcoesDaColetaAtiva { Proxy = { OAuth2 = { Url = emissor.Endereco, ClientId = "coletor", ClientSecret = "segredo-local" } } };
        using var cliente = new HttpClient();
        using var token = new TokenOAuth2(cliente, opcoes, relogio);

        var primeiros = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => token.ObterAsync(CancellationToken.None).AsTask()));
        Assert.Single(primeiros.Distinct());
        Assert.Equal(["client_credentials"], emissor.Concessoes);

        relogio.Advance(TimeSpan.FromSeconds(91));
        var renovado = await token.ObterAsync(CancellationToken.None);
        Assert.NotEqual(primeiros[0], renovado);
        Assert.Equal("refresh_token", emissor.Concessoes[^1]);

        await token.InvalidarAsync(renovado, CancellationToken.None);
        Assert.NotEqual(renovado, await token.ObterAsync(CancellationToken.None));
        Assert.Equal("TokenOAuth2", token.ToString());
    }

    [Fact]
    public async Task Credenciais_recusadas_falham_sem_mostrar_o_segredo()
    {
        await using var emissor = await EmissorDeTokenFalso.IniciarAsync();
        var opcoes = new OpcoesDaColetaAtiva { Proxy = { OAuth2 = { Url = emissor.Endereco, ClientId = "coletor", ClientSecret = "errado" } } };
        using var cliente = new HttpClient();
        using var token = new TokenOAuth2(cliente, opcoes, TimeProvider.System);

        var erro = await Assert.ThrowsAsync<InvalidOperationException>(() => token.ObterAsync(CancellationToken.None).AsTask());

        Assert.DoesNotContain("errado", erro.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("errado", opcoes.Proxy.ToString(), StringComparison.Ordinal);
    }
}
