using System.Net;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>O gateway conta as respostas 2XX dos produtos na cota da instituição (T021, RN35, ADR-007).</summary>
public sealed class ConsumoDosProdutosTests(ContainersFixture containers)
{
    [Fact(Timeout = 120_000)]
    public async Task Cada_2xx_de_um_app_em_endpoint_com_limite_soma_em_produtos()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var gateway = await AmbienteDoGateway.CriarAsync(configuracao: new Dictionary<string, string?>
        {
            ["Coletor:Gateway:ContarConsumo"] = "true",
            ["Coletor:Redis:Conexao"] = containers.ConexaoDoRedis,
        });
        using var redis = await ConnectionMultiplexer.ConnectAsync(containers.ConexaoDoRedis);
        var conta = $"conta-{Guid.NewGuid():N}";

        for (var i = 0; i < 3; i++)
        {
            using var resposta = await gateway.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, $"/open-banking/accounts/v2/accounts/{conta}/balances"), ct);
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        await gateway.EsperarAsync(gateway.Pcm.Estado, 3);
        var servidor = redis.GetServer(redis.GetEndPoints()[0]);
        RedisKey? chave = null;
        for (var tentativa = 0; tentativa < 50 && chave is null; tentativa++)
        {
            chave = servidor.Keys(pattern: $"cota:*:/open-banking/accounts/v2/accounts/{{accountId}}/balances:{conta}:*").Cast<RedisKey?>().FirstOrDefault();
            await Task.Delay(100, ct);
        }

        Assert.NotNull(chave);
        Assert.Equal(3, (long)await redis.GetDatabase().HashGetAsync(chave.Value, "produtos"));
        Assert.DoesNotContain("90012345678", chave.Value.ToString(), StringComparison.Ordinal);
    }
}
