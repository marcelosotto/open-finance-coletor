using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>
/// O cadastro das transmissoras na coleção <c>transmissoras</c>, que a saúde da spec 007 já lê para o nome (UC17,
/// research R3). Cada escrita é condicional à versão e vai para o histórico, na seção <c>transmissoras</c>.
/// </summary>
public sealed class TransmissorasMongo(IMongoDatabase banco, TimeProvider? relogio = null) : ITransmissoras
{
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;

    public const string Colecao = "transmissoras";

    private readonly IMongoDatabase _banco = banco ?? throw new ArgumentNullException(nameof(banco));

    private readonly IMongoCollection<BsonDocument> _colecao = banco
        .WithWriteConcern(WriteConcern.WMajority)
        .WithReadConcern(ReadConcern.Majority)
        .GetCollection<BsonDocument>(Colecao);

    private readonly IMongoCollection<BsonDocument> _historico = banco.WithWriteConcern(WriteConcern.WMajority).GetCollection<BsonDocument>(ColecoesDaColeta.Historico);

    private static FilterDefinitionBuilder<BsonDocument> Filtro => Builders<BsonDocument>.Filter;

    public async Task<Pagina<Transmissora>> ListarAsync(int limite, string? depoisDe, CancellationToken cancellationToken)
    {
        var filtro = depoisDe is null ? Filtro.Empty : Filtro.Gt("_id", depoisDe);
        var documentos = await _colecao.Find(filtro).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var itens = documentos.Take(limite).Select(Ler).ToList();
        return new Pagina<Transmissora>(itens, documentos.Count > limite ? itens[^1].OrganisationId : null);
    }

    public async Task<Transmissora?> ObterAsync(string organisationId, CancellationToken cancellationToken)
    {
        var documento = await _colecao.Find(Filtro.Eq("_id", Normalizar(organisationId))).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null ? null : Ler(documento);
    }

    public async Task<Transmissora> CadastrarAsync(string organisationId, string nome, bool ativa, Autoria autoria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(autoria);
        var id = Normalizar(organisationId);
        var agora = _relogio.GetUtcNow();
        var documento = new BsonDocument { ["_id"] = id, ["nome"] = nome, ["ativa"] = ativa, ["versao"] = 1L, ["atualizadoEm"] = new BsonDateTime(agora.UtcDateTime) };
        var registro = RepositorioDeSecoesMongo.Registro(Secoes.Transmissoras, id, 1, "cadastrar_transmissora", autoria, BsonNull.Value, Valor(documento), agora);
        try
        {
            await TransacaoMongo.ExecutarAsync(
                _banco,
                async (sessao, ct) =>
                {
                    await _colecao.InsertOneAsync(sessao, documento, cancellationToken: ct).ConfigureAwait(false);
                    await _historico.InsertOneAsync(sessao, registro, cancellationToken: ct).ConfigureAwait(false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new TransmissoraRepetidaException();
        }

        return Ler(documento);
    }

    public async Task<Transmissora?> MudarAsync(string organisationId, long versaoLida, string? nome, bool? ativa, Autoria autoria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(autoria);
        var id = Normalizar(organisationId);
        var agora = _relogio.GetUtcNow();
        var u = Builders<BsonDocument>.Update;
        var mudancas = new List<UpdateDefinition<BsonDocument>> { u.Inc("versao", 1L), u.Set("atualizadoEm", new BsonDateTime(agora.UtcDateTime)) };
        if (nome is not null)
        {
            mudancas.Add(u.Set("nome", nome));
        }

        if (ativa is { } valor)
        {
            mudancas.Add(u.Set("ativa", valor));
        }

        var gravado = await TransacaoMongo.ExecutarAsync<BsonDocument?>(
            _banco,
            async (sessao, ct) =>
            {
                var antes = await _colecao.FindOneAndUpdateAsync(
                    sessao,
                    Filtro.Eq("_id", id) & Filtro.Eq("versao", versaoLida),
                    u.Combine(mudancas),
                    new FindOneAndUpdateOptions<BsonDocument> { ReturnDocument = ReturnDocument.Before },
                    ct).ConfigureAwait(false);
                if (antes is null)
                {
                    return null;
                }

                var depois = await _colecao.Find(sessao, Filtro.Eq("_id", id)).FirstAsync(ct).ConfigureAwait(false);
                await _historico.InsertOneAsync(
                    sessao,
                    RepositorioDeSecoesMongo.Registro(Secoes.Transmissoras, id, depois["versao"].ToInt64(), "alterar_transmissora", autoria, Valor(antes), Valor(depois), agora),
                    cancellationToken: ct).ConfigureAwait(false);
                return depois;
            },
            cancellationToken).ConfigureAwait(false);
        if (gravado is null)
        {
            return await ObterAsync(id, cancellationToken).ConfigureAwait(false) is null ? null : throw new TransmissoraDesatualizadaException();
        }

        return Ler(gravado);
    }

    public async Task<IReadOnlySet<string>> DesligadasAsync(CancellationToken cancellationToken)
    {
        var ids = await _colecao.Find(Filtro.Eq("ativa", false)).Project(Builders<BsonDocument>.Projection.Include("_id"))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return ids.Select(d => d["_id"].AsString).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string Normalizar(string organisationId) => Guid.TryParse(organisationId, out var id) ? id.ToString("D") : organisationId.Trim();

    private static BsonDocument Valor(BsonDocument d) => new() { ["nome"] = d["nome"], ["ativa"] = d["ativa"] };

    private static Transmissora Ler(BsonDocument d) =>
        new(d["_id"].AsString, d.GetValue("nome", d["_id"]).AsString, d.GetValue("ativa", true).ToBoolean(), d.GetValue("versao", 1L).ToInt64(), d.Contains("atualizadoEm") ? JsonBson.Data(d["atualizadoEm"]) : DateTimeOffset.UnixEpoch);
}
