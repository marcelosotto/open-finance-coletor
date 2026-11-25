using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Consentimentos;

/// <summary>
/// A base de consentimentos no MongoDB (data-model). A gravação é condicional pelo <c>atualizadoEm</c>, numa só
/// operação: duas instâncias com versões diferentes terminam com a mais nova (research R3). Sem documento nem conta
/// em claro.
/// </summary>
public sealed class BaseDeConsentimentosMongo(IMongoDatabase banco) : IBaseDeConsentimentos
{
    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .WithWriteConcern(WriteConcern.WMajority)
        .GetCollection<BsonDocument>(ColecoesDaColeta.Consentimentos);

    private static FilterDefinitionBuilder<BsonDocument> Filtro => Builders<BsonDocument>.Filter;

    public async Task<ResultadoDaGravacao> GravarAsync(Consentimento consentimento, DateTimeOffset gravadoEm, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consentimento);
        var atualizadoEm = Bson(consentimento.AtualizadoEm);
        var filtro = Filtro.Eq("_id", consentimento.ConsentId) & Filtro.Lt("atualizadoEm", atualizadoEm);
        if (consentimento.Estado != EstadosDoConsentimento.Rejeitado)
        {
            // A rejeição é final: só uma versão REJECTED substitui outra REJECTED.
            filtro &= Filtro.Ne("estado", EstadosDoConsentimento.Rejeitado);
        }

        for (var tentativa = 0; tentativa < 3; tentativa++)
        {
            try
            {
                await _colecao.UpdateOneAsync(filtro, Atualizacao(consentimento, gravadoEm), new UpdateOptions { IsUpsert = true }, cancellationToken)
                    .ConfigureAwait(false);
                return ResultadoDaGravacao.Gravado;
            }
            catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                var gravada = await VersaoAsync(consentimento.ConsentId, cancellationToken).ConfigureAwait(false);
                switch (VersaoMaisNova.Decidir(gravada, consentimento))
                {
                    case DecisaoDaVersao.SemMudanca:
                        return ResultadoDaGravacao.SemMudanca;
                    case DecisaoDaVersao.ForaDoContrato:
                        return ResultadoDaGravacao.ForaDoContrato;
                    default:
                        // Outra instância gravou no meio; tenta de novo com a versão atual.
                        continue;
                }
            }
        }

        return ResultadoDaGravacao.SemMudanca;
    }

    public async Task MarcarConferidosAsync(IReadOnlyCollection<string> consentIds, DateTimeOffset conferidoEm, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consentIds);
        if (consentIds.Count == 0)
        {
            return;
        }

        await _colecao.UpdateManyAsync(
            Filtro.In("_id", consentIds),
            Builders<BsonDocument>.Update.Set("conferidoEm", Bson(conferidoEm)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> AtivosNaoConferidosDesdeAsync(DateTimeOffset inicio, CancellationToken cancellationToken)
    {
        var marco = Bson(inicio);
        var filtro = Filtro.Eq("estado", EstadosDoConsentimento.Autorizado)
            & Filtro.Lt("gravadoEm", marco)
            & (Filtro.Exists("conferidoEm", false) | Filtro.Lt("conferidoEm", marco));
        var ids = await _colecao.Find(filtro)
            .Project(Builders<BsonDocument>.Projection.Include("_id"))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return ids.ConvertAll(d => d["_id"].AsString);
    }

    public async Task<bool> VaziaAsync(CancellationToken cancellationToken) =>
        !await _colecao.Find(FilterDefinition<BsonDocument>.Empty).Limit(1).AnyAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>A versão gravada, para decidir depois de um conflito.</summary>
    private async Task<VersaoGravada?> VersaoAsync(string consentId, CancellationToken cancellationToken)
    {
        var documento = await _colecao.Find(Filtro.Eq("_id", consentId))
            .Project(Builders<BsonDocument>.Projection.Include("atualizadoEm").Include("estado"))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null
            ? null
            : new VersaoGravada(new DateTimeOffset(documento["atualizadoEm"].ToUniversalTime()), documento["estado"].AsString);
    }

    private static UpdateDefinition<BsonDocument> Atualizacao(Consentimento c, DateTimeOffset gravadoEm)
    {
        var contas = new BsonArray(c.Contas.Count);
        for (var i = 0; i < c.Contas.Count; i++)
        {
            contas.Add(new BsonDocument { ["accountId"] = c.Contas[i].AccountId, ["accountHash"] = c.Contas[i].AccountHash });
        }

        var u = Builders<BsonDocument>.Update;
        return u.Combine(
            u.Set("serverOrgId", c.ServerOrgId.ToString("D")),
            u.Set("endpointUriPrefix", c.EndpointUriPrefix),
            u.Set("estado", c.Estado),
            u.Set("permissoes", new BsonArray(c.Permissoes)),
            u.Set<BsonValue>("expiraEm", c.ExpiraEm is { } expira ? Bson(expira) : BsonNull.Value),
            u.Set("atualizadoEm", Bson(c.AtualizadoEm)),
            u.Set<BsonValue>("rejection", c.Rejeicao is { } r ? new BsonDocument { ["rejectedBy"] = r.RejectedBy, ["reasonCode"] = r.ReasonCode } : BsonNull.Value),
            u.Set("documentHash", c.DocumentHash),
            u.Set("versaoDaChave", c.VersaoDaChave),
            u.Set("contas", contas),
            u.Set("gravadoEm", Bson(gravadoEm)));
    }

    /// <summary>O BSON guarda milissegundos: a comparação usa a mesma precisão.</summary>
    internal static BsonDateTime Bson(DateTimeOffset instante) => new(instante.UtcDateTime);
}
