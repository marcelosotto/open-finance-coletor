using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>
/// Travas com lease e número na coleção <c>travas</c> (research R8). O número cresce a cada posse, para a instância
/// que perdeu a trava não renovar nem soltar a posse de outra.
/// </summary>
public sealed class TravasMongo(IMongoDatabase banco) : ITravas
{
    public const string PedidoDeListaInteira = "pedido-de-lista-inteira";

    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .WithWriteConcern(WriteConcern.WMajority)
        .GetCollection<BsonDocument>(ColecoesDaColeta.Travas);

    private static FilterDefinitionBuilder<BsonDocument> Filtro => Builders<BsonDocument>.Filter;

    public async Task<long?> TentarPegarAsync(string nome, string dono, DateTimeOffset agora, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var livre = Filtro.Eq("_id", nome) & (Filtro.Lte("ate", new BsonDateTime(agora.UtcDateTime)) | Filtro.Eq("dono", dono));
        var u = Builders<BsonDocument>.Update;
        try
        {
            var documento = await _colecao.FindOneAndUpdateAsync(
                livre,
                u.Combine(u.Set("dono", dono), u.Set("ate", new BsonDateTime(ate.UtcDateTime)), u.Inc("numero", 1L)),
                new FindOneAndUpdateOptions<BsonDocument> { IsUpsert = true, ReturnDocument = ReturnDocument.After },
                cancellationToken).ConfigureAwait(false);
            return documento["numero"].ToInt64();
        }
        catch (MongoCommandException erro) when (erro.Code == 11000)
        {
            return null;
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return null;
        }
    }

    public async Task<bool> RenovarAsync(string nome, string dono, long numero, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var resultado = await _colecao.UpdateOneAsync(
            Posse(nome, dono, numero),
            Builders<BsonDocument>.Update.Set("ate", new BsonDateTime(ate.UtcDateTime)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return resultado.MatchedCount == 1;
    }

    public Task SoltarAsync(string nome, string dono, long numero, CancellationToken cancellationToken) =>
        _colecao.UpdateOneAsync(
            Posse(nome, dono, numero),
            Builders<BsonDocument>.Update.Set("ate", new BsonDateTime(DateTime.UnixEpoch)),
            cancellationToken: cancellationToken);

    public Task PedirListaInteiraAsync(DateTimeOffset em, string versaoDaChave, CancellationToken cancellationToken)
    {
        var u = Builders<BsonDocument>.Update;
        return _colecao.UpdateOneAsync(
            Filtro.Eq("_id", PedidoDeListaInteira),
            u.Combine(u.Max("pedidoEm", new BsonDateTime(em.UtcDateTime)), u.Set("versaoDaChave", versaoDaChave)),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
    }

    public Task<bool> HaPedidoDeListaInteiraAsync(CancellationToken cancellationToken) =>
        _colecao.Find(Filtro.Eq("_id", PedidoDeListaInteira)).AnyAsync(cancellationToken);

    public Task AtenderPedidoDeListaInteiraAsync(DateTimeOffset ate, CancellationToken cancellationToken) =>
        _colecao.DeleteOneAsync(
            Filtro.Eq("_id", PedidoDeListaInteira) & Filtro.Lte("pedidoEm", new BsonDateTime(ate.UtcDateTime)),
            cancellationToken);

    private static FilterDefinition<BsonDocument> Posse(string nome, string dono, long numero) =>
        Filtro.Eq("_id", nome) & Filtro.Eq("dono", dono) & Filtro.Eq("numero", numero);
}
