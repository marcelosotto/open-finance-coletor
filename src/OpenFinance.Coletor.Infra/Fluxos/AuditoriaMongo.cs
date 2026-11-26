using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Configuracao;

namespace OpenFinance.Coletor.Infra.Fluxos;

/// <summary>A auditoria das mudanças feitas pela operação, na coleção <c>auditoria</c> (RN84, data model).</summary>
public sealed class AuditoriaMongo(IMongoDatabase banco) : IAuditoria, ILeituraDaAuditoria
{
    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .WithWriteConcern(WriteConcern.WMajority)
        .GetCollection<BsonDocument>(ColecoesDaColeta.Auditoria);

    public Task GravarAsync(RegistroDeAuditoria registro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registro);
        return _colecao.InsertOneAsync(
            new BsonDocument
            {
                ["fluxoId"] = registro.FluxoId,
                ["acao"] = registro.Acao,
                ["usuario"] = registro.Usuario,
                ["motivo"] = registro.Motivo,
                ["antes"] = Documento(registro.Antes),
                ["depois"] = Documento(registro.Depois),
                ["em"] = new BsonDateTime(registro.Em.UtcDateTime),
                ["correlationId"] = registro.CorrelationId,
                ["perfil"] = registro.Perfil is null ? BsonNull.Value : registro.Perfil,
                ["aprovador"] = registro.Aprovador is null ? BsonNull.Value : registro.Aprovador,
                ["propostaId"] = registro.PropostaId is null ? BsonNull.Value : registro.PropostaId,
            },
            cancellationToken: cancellationToken);
    }

    public async Task<Pagina<RegistroLido>> ListarAsync(string fluxoId, int limite, string? depoisDe, CancellationToken cancellationToken)
    {
        var filtro = Builders<BsonDocument>.Filter.Eq("fluxoId", fluxoId) & JsonBson.AntesDe(depoisDe);
        var documentos = await _colecao.Find(filtro).Sort(Builders<BsonDocument>.Sort.Descending("em").Descending("_id")).Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var itens = documentos.Take(limite).Select(d => new RegistroLido(
            d["_id"].ToString()!,
            d["fluxoId"].AsString,
            d["acao"].AsString,
            d["usuario"].AsString,
            JsonBson.Texto(d, "perfil"),
            d["motivo"].AsString,
            JsonBson.Texto(d, "aprovador"),
            JsonBson.Texto(d, "propostaId"),
            JsonBson.Texto(d, "correlationId"),
            JsonBson.Json(d["antes"]),
            JsonBson.Json(d["depois"]),
            JsonBson.Data(d["em"]))).ToList();
        var proxima = documentos.Count > limite ? JsonBson.ChaveDeData(itens[^1].Em, itens[^1].Id) : null;
        return new Pagina<RegistroLido>(itens, proxima);
    }

    private static BsonDocument Documento(IReadOnlyDictionary<string, object?> campos)
    {
        var documento = new BsonDocument();
        foreach (var (chave, valor) in campos)
        {
            documento[chave] = valor is null ? BsonNull.Value : BsonValue.Create(valor);
        }

        return documento;
    }
}
