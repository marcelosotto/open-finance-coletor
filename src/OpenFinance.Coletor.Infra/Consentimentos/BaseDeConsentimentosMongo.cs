using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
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
        var maisNova = Filtro.Lt("atualizadoEm", atualizadoEm);
        if (consentimento.Estado != EstadosDoConsentimento.Rejeitado)
        {
            // A rejeição é final: só uma versão REJECTED substitui outra REJECTED.
            maisNova &= Filtro.Ne("estado", EstadosDoConsentimento.Rejeitado);
        }

        // A mesma versão com o pseudônimo de outra chave é regravada: é a troca da chave (FR-007).
        var outraChave = Filtro.Eq("atualizadoEm", atualizadoEm) & Filtro.Ne("versaoDaChave", consentimento.VersaoDaChave);
        var filtro = Filtro.Eq("_id", consentimento.ConsentId) & (maisNova | outraChave);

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

    public async Task<Consentimento?> ObterAsync(string consentId, CancellationToken cancellationToken)
    {
        var documento = await _colecao.Find(Filtro.Eq("_id", consentId)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null ? null : ParaConsentimento(documento);
    }

    public Task GravarRecursosAsync(string consentId, IReadOnlyList<RecursoDaApi> recursos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recursos);
        var lista = new BsonArray(recursos.Count);
        for (var i = 0; i < recursos.Count; i++)
        {
            lista.Add(new BsonDocument { ["tipo"] = recursos[i].Tipo, ["resourceId"] = recursos[i].ResourceId, ["status"] = recursos[i].Status });
        }

        return _colecao.UpdateOneAsync(Filtro.Eq("_id", consentId), Builders<BsonDocument>.Update.Set("recursos", lista), cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<(Consentimento Consentimento, IReadOnlyList<RecursoDaApi> Recursos)>> ComRecursosDaFamiliaAsync(
        IReadOnlyCollection<string> tipos, string? depoisDe, int limite, CancellationToken cancellationToken)
    {
        var filtro = Filtro.In("recursos.tipo", tipos);
        if (depoisDe is not null)
        {
            filtro &= Filtro.Gt("_id", depoisDe);
        }

        var documentos = await _colecao.Find(filtro).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).Limit(limite)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return documentos.ConvertAll(d => (ParaConsentimento(d), (IReadOnlyList<RecursoDaApi>)Recursos(d)));
    }

    public async Task<IReadOnlyDictionary<string, long>> ContarPorEstadoAsync(CancellationToken cancellationToken)
    {
        var grupos = await _colecao.Aggregate()
            .Group(new BsonDocument { ["_id"] = "$estado", ["n"] = new BsonDocument("$sum", 1) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return grupos.ToDictionary(g => g["_id"].AsString, g => g["n"].ToInt64(), StringComparer.Ordinal);
    }

    public Task<bool> HaPseudonimoDeOutraVersaoAsync(string versaoAtiva, CancellationToken cancellationToken) =>
        _colecao.Find(Filtro.Ne("versaoDaChave", versaoAtiva)).Limit(1).AnyAsync(cancellationToken);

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

    private static Consentimento ParaConsentimento(BsonDocument d)
    {
        var contas = new List<ContaDoConsentimento>();
        if (d.TryGetValue("contas", out var lista) && lista.IsBsonArray)
        {
            foreach (var conta in lista.AsBsonArray)
            {
                contas.Add(new ContaDoConsentimento(conta["accountId"].AsString, conta["accountHash"].AsString));
            }
        }

        return new Consentimento
        {
            ConsentId = d["_id"].AsString,
            ServerOrgId = Guid.Parse(d["serverOrgId"].AsString),
            EndpointUriPrefix = d["endpointUriPrefix"].AsString,
            Estado = d["estado"].AsString,
            Permissoes = d["permissoes"].AsBsonArray.Select(p => p.AsString).ToList(),
            ExpiraEm = d.GetValue("expiraEm", BsonNull.Value) is { IsValidDateTime: true } expira ? new DateTimeOffset(expira.ToUniversalTime()) : null,
            AtualizadoEm = new DateTimeOffset(d["atualizadoEm"].ToUniversalTime()),
            Rejeicao = d.GetValue("rejection", BsonNull.Value) is { IsBsonDocument: true } r
                ? new Rejeicao(r["rejectedBy"].AsString, r["reasonCode"].AsString)
                : null,
            DocumentHash = d["documentHash"].AsString,
            VersaoDaChave = d["versaoDaChave"].AsString,
            Contas = contas,
        };
    }

    private static List<RecursoDaApi> Recursos(BsonDocument d)
    {
        var recursos = new List<RecursoDaApi>();
        if (d.TryGetValue("recursos", out var lista) && lista.IsBsonArray)
        {
            foreach (var r in lista.AsBsonArray)
            {
                recursos.Add(new RecursoDaApi(r["tipo"].AsString, r["resourceId"].AsString, r["status"].AsString));
            }
        }

        return recursos;
    }

    /// <summary>O BSON guarda milissegundos: a comparação usa a mesma precisão.</summary>
    internal static BsonDateTime Bson(DateTimeOffset instante) => new(instante.UtcDateTime);
}
