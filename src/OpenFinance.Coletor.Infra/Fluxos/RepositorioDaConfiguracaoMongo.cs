using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Configuracao;

namespace OpenFinance.Coletor.Infra.Fluxos;

/// <summary>
/// A seção <c>fluxos</c> da coleção <c>configuracao</c>, com versão, e o histórico de cada mudança na coleção
/// <c>historico</c> (UC12, RN84, research R6). A gravação é condicional à versão lida.
/// </summary>
public sealed class RepositorioDaConfiguracaoMongo(IMongoDatabase banco) : IRepositorioDaConfiguracao
{
    public const string Secao = "fluxos";

    public const string UsuarioDaSemente = "sistema";

    private readonly IMongoDatabase _banco = banco ?? throw new ArgumentNullException(nameof(banco));

    private readonly IMongoCollection<BsonDocument> _configuracao = banco
        .WithWriteConcern(WriteConcern.WMajority)
        .WithReadConcern(ReadConcern.Majority)
        .GetCollection<BsonDocument>(ColecoesDaColeta.Configuracao);

    private readonly IMongoCollection<BsonDocument> _historico = banco.WithWriteConcern(WriteConcern.WMajority).GetCollection<BsonDocument>(ColecoesDaColeta.Historico);

    private static FilterDefinitionBuilder<BsonDocument> Filtro => Builders<BsonDocument>.Filter;

    public async Task<VersaoDaConfiguracao?> LerAsync(CancellationToken cancellationToken)
    {
        var documento = await _configuracao.Find(Filtro.Eq("_id", Secao)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null
            ? null
            : new VersaoDaConfiguracao(documento["versao"].ToInt64(), Ler(documento["valor"].AsBsonDocument), new DateTimeOffset(documento["atualizadoEm"].ToUniversalTime(), TimeSpan.Zero));
    }

    public async Task<bool> SemearAsync(ConfiguracaoDeFluxos inicial, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inicial);
        try
        {
            return await TransacaoMongo.ExecutarAsync(
                _banco,
                async (sessao, ct) =>
                {
                    await _configuracao.InsertOneAsync(
                        sessao,
                        new BsonDocument { ["_id"] = Secao, ["versao"] = 1L, ["valor"] = Documento(inicial), ["atualizadoEm"] = new BsonDateTime(agora.UtcDateTime) },
                        cancellationToken: ct).ConfigureAwait(false);
                    await GravarHistoricoAsync(sessao, 1, null, inicial, UsuarioDaSemente, "valor inicial da configuração do serviço (Coletor:Fluxos)", "semente", agora, ct)
                        .ConfigureAwait(false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<bool> GravarAsync(MudancaDeConfiguracao mudanca, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mudanca);
        var nova = mudanca.VersaoLida + 1;
        return await TransacaoMongo.ExecutarAsync(
            _banco,
            async (sessao, ct) =>
            {
                var antes = await _configuracao.FindOneAndUpdateAsync(
                    sessao,
                    Filtro.Eq("_id", Secao) & Filtro.Eq("versao", mudanca.VersaoLida),
                    Builders<BsonDocument>.Update.Combine(
                        Builders<BsonDocument>.Update.Set("versao", nova),
                        Builders<BsonDocument>.Update.Set("valor", Documento(mudanca.Nova)),
                        Builders<BsonDocument>.Update.Set("atualizadoEm", new BsonDateTime(agora.UtcDateTime))),
                    new FindOneAndUpdateOptions<BsonDocument> { ReturnDocument = ReturnDocument.Before },
                    ct).ConfigureAwait(false);
                if (antes is null)
                {
                    return false;
                }

                var valorAntes = Ler(antes["valor"].AsBsonDocument);
                await GravarHistoricoAsync(sessao, nova, valorAntes, mudanca.Nova, mudanca.Usuario!, mudanca.Motivo!, mudanca.CorrelationId, agora, ct, mudanca.Perfil, mudanca.Aprovador, mudanca.PropostaId)
                    .ConfigureAwait(false);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    internal static BsonDocument Documento(ConfiguracaoDeFluxos configuracao) => new()
    {
        ["ligados"] = new BsonArray(configuracao.Ligados.Select(l => new BsonDocument { ["familia"] = l.Familia, ["fluxo"] = l.Fluxo, ["periodicidade"] = l.Periodicidade })),
        ["periodicidadeDeRecursos"] = configuracao.PeriodicidadeDeRecursos,
        ["versoesDesligadas"] = new BsonArray(configuracao.VersoesDesligadas),
    };

    internal static ConfiguracaoDeFluxos Ler(BsonDocument valor) => new()
    {
        Ligados = [.. valor["ligados"].AsBsonArray.Select(l => new FluxoLigado(l["familia"].AsString, l["fluxo"].AsString, l["periodicidade"].AsString))],
        PeriodicidadeDeRecursos = valor["periodicidadeDeRecursos"].AsString,
        VersoesDesligadas = [.. valor.GetValue("versoesDesligadas", new BsonArray()).AsBsonArray.Select(v => v.AsString)],
    };

    private Task GravarHistoricoAsync(
        IClientSessionHandle sessao,
        long versao,
        ConfiguracaoDeFluxos? antes,
        ConfiguracaoDeFluxos depois,
        string usuario,
        string motivo,
        string correlationId,
        DateTimeOffset agora,
        CancellationToken cancellationToken,
        string? perfil = null,
        string? aprovador = null,
        string? propostaId = null) =>
        _historico.InsertOneAsync(
            sessao,
            new BsonDocument
            {
                ["secao"] = Secao,
                ["chave"] = Secao,
                ["acao"] = antes is null ? "semente" : "alterar",
                ["perfil"] = (BsonValue?)perfil ?? BsonNull.Value,
                ["aprovador"] = (BsonValue?)aprovador ?? BsonNull.Value,
                ["propostaId"] = (BsonValue?)propostaId ?? BsonNull.Value,
                ["versao"] = versao,
                ["usuario"] = usuario,
                ["motivo"] = motivo,
                ["antes"] = antes is null ? BsonNull.Value : Documento(antes),
                ["depois"] = Documento(depois),
                ["em"] = new BsonDateTime(agora.UtcDateTime),
                ["correlationId"] = correlationId,
            },
            cancellationToken: cancellationToken);
}
