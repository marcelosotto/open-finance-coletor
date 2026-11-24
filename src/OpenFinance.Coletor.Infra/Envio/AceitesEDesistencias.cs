using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;

namespace OpenFinance.Coletor.Infra.Envio;

/// <summary>Para a coleta ativa (spec 005): os aceites de cada destino de uma paginação (RN16).</summary>
public interface IRegistroDeAceites
{
    ValueTask<IReadOnlyDictionary<Destino, int>> ContarAsync(string correlationId, CancellationToken cancellationToken);

    /// <summary>Apaga quando a coleta termina ou é marcada como não finalizada.</summary>
    ValueTask ApagarAsync(string correlationId, CancellationToken cancellationToken);
}

/// <summary>Para a coleta ativa (spec 005): as paginações cujo envio desistiu depois do prazo (RN63).</summary>
public interface IAvisosDeDesistencia
{
    ValueTask<IReadOnlyList<string>> LerAsync(DateTimeOffset desde, CancellationToken cancellationToken);
}

/// <summary>A coleção <c>aceites</c>: só <c>eventId</c>, destino, <c>correlationId</c> e hora (RN62).</summary>
public sealed class RegistroDeAceites(IMongoClient cliente, OpcoesDoBufferDuravel duravel) : IRegistroDeAceites
{
    private readonly IMongoCollection<BsonDocument> _aceites = cliente.GetDatabase(duravel.Banco).GetCollection<BsonDocument>(BufferDuravelMongo.ColecaoDeAceites);

    public async ValueTask<IReadOnlyDictionary<Destino, int>> ContarAsync(string correlationId, CancellationToken cancellationToken)
    {
        var documentos = await _aceites.Find(Builders<BsonDocument>.Filter.Eq("correlationId", correlationId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return Enum.GetValues<Destino>().ToDictionary(d => d, d => documentos.Count(x => x["destino"].AsString == d.Texto()));
    }

    public async ValueTask ApagarAsync(string correlationId, CancellationToken cancellationToken) =>
        await _aceites.DeleteManyAsync(Builders<BsonDocument>.Filter.Eq("correlationId", correlationId), cancellationToken).ConfigureAwait(false);
}

/// <summary>A coleção <c>desistencias</c>.</summary>
public sealed class AvisosDeDesistencia(IMongoClient cliente, OpcoesDoBufferDuravel duravel) : IAvisosDeDesistencia
{
    private readonly IMongoCollection<BsonDocument> _desistencias = cliente.GetDatabase(duravel.Banco).GetCollection<BsonDocument>(BufferDuravelMongo.ColecaoDeDesistencias);

    public async ValueTask<IReadOnlyList<string>> LerAsync(DateTimeOffset desde, CancellationToken cancellationToken)
    {
        var documentos = await _desistencias.Find(Builders<BsonDocument>.Filter.Gte("em", desde.UtcDateTime))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. documentos.Select(d => d["correlationId"].AsString).Distinct(StringComparer.Ordinal)];
    }
}
