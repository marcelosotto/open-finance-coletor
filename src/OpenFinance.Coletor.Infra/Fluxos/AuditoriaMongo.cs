using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Fluxos;

/// <summary>A auditoria das mudanças feitas pela operação, na coleção <c>auditoria</c> (RN84, data model).</summary>
public sealed class AuditoriaMongo(IMongoDatabase banco) : IAuditoria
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
            },
            cancellationToken: cancellationToken);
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
