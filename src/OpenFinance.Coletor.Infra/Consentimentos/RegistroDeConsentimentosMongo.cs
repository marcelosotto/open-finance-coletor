using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Consentimentos;

/// <summary>
/// O registro de consentimentos do gateway lendo a base de consentimentos (FR-009, research R11). Só lê: a base é
/// mantida pelo papel <c>coleta</c>. A projeção traz só o que a medição usa. Um consentimento revogado continua
/// resolvido: a revogação só para a coleta ativa (US2, cenário 2).
/// </summary>
public sealed class RegistroDeConsentimentosMongo(IMongoDatabase banco) : IRegistroDeConsentimentos
{
    private static readonly ProjectionDefinition<BsonDocument> Projecao = Builders<BsonDocument>.Projection
        .Include("serverOrgId")
        .Include("endpointUriPrefix")
        .Include("documentHash")
        .Include("versaoDaChave")
        .Include("contas");

    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .GetCollection<BsonDocument>(ColecoesDaColeta.Consentimentos);

    public async ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken)
    {
        var documento = await _colecao.Find(Builders<BsonDocument>.Filter.Eq("_id", consentId))
            .Project(Projecao)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (documento is null
            || documento.GetValue("serverOrgId", BsonNull.Value) is not { IsString: true } org
            || !Guid.TryParse(org.AsString, out var serverOrgId))
        {
            return null;
        }

        var contas = new Dictionary<string, string>(StringComparer.Ordinal);
        if (documento.TryGetValue("contas", out var lista) && lista.IsBsonArray)
        {
            foreach (var conta in lista.AsBsonArray)
            {
                contas[conta["accountId"].AsString] = conta["accountHash"].AsString;
            }
        }

        return new ConsentimentoResolvido(
            consentId,
            serverOrgId,
            documento["endpointUriPrefix"].AsString,
            documento.GetValue("documentHash", BsonNull.Value) is { IsString: true } hash ? hash.AsString : null,
            documento.GetValue("versaoDaChave", BsonNull.Value) is { IsString: true } versao ? versao.AsString : null,
            contas);
    }
}
