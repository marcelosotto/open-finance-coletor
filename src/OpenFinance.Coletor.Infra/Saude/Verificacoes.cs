using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Operacao.Saude;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Infra.Saude;

/// <summary>O MongoDB responde ao <c>ping</c>.</summary>
public sealed class VerificacaoDoMongo(IMongoClient cliente) : IVerificacaoDeProntidao
{
    public string Nome => "MongoDB";

    public async Task<bool> VerificarAsync(CancellationToken cancellationToken)
    {
        var resposta = await cliente.GetDatabase("admin")
            .RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return resposta.GetValue("ok", 0).ToDouble() >= 1;
    }
}

/// <summary>O Redis responde ao <c>PING</c>.</summary>
public sealed class VerificacaoDoRedis(IConnectionMultiplexer conexao) : IVerificacaoDeProntidao
{
    public string Nome => "Redis";

    public async Task<bool> VerificarAsync(CancellationToken cancellationToken)
    {
        if (!conexao.IsConnected)
        {
            return false;
        }

        await conexao.GetDatabase().PingAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
