using Testcontainers.MongoDb;
using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(OpenFinance.Coletor.Testes.Integracao.Infraestrutura.ContainersFixture))]

namespace OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

/// <summary>
/// Sobe MongoDB e Redis com Testcontainers. Sem Docker, falha com "infraestrutura indisponível":
/// nenhum teste de integração é pulado em silêncio (FR-017).
/// </summary>
public sealed class ContainersFixture : IAsyncLifetime
{
    /// <summary>Endereço do Docker forçado (opcional). Serve para provar a falha sem infraestrutura.</summary>
    private static readonly string? Endereco = Environment.GetEnvironmentVariable("COLETOR_DOCKER_ENDPOINT");

    private readonly MongoDbContainer _mongo = Endereco is null
        ? new MongoDbBuilder("mongo:8.0").WithReplicaSet().Build()
        : new MongoDbBuilder("mongo:8.0").WithReplicaSet().WithDockerEndpoint(Endereco).Build();

    public RedisContainer Redis { get; } = Endereco is null
        ? new RedisBuilder("redis:7.4").Build()
        : new RedisBuilder("redis:7.4").WithDockerEndpoint(Endereco).Build();

    public string ConexaoDoMongo => _mongo.GetConnectionString();

    public string ConexaoDoRedis => Redis.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        try
        {
            await Task.WhenAll(_mongo.StartAsync(), Redis.StartAsync());
        }
        catch (Exception erro)
        {
            throw new InvalidOperationException($"infraestrutura indisponível: {erro.Message}", erro);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _mongo.DisposeAsync();
        await Redis.DisposeAsync();
    }
}
