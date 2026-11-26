using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Fluxos;

/// <summary>
/// A seção <c>fluxos</c> da coleção <c>configuracao</c>, com versão, e o histórico de cada mudança na coleção
/// <c>historico</c> (UC12, RN84, research R6). A gravação é condicional à versão lida.
/// </summary>
public sealed class RepositorioDaConfiguracaoMongo(IMongoDatabase banco) : IRepositorioDaConfiguracao
{
    public const string Secao = "fluxos";

    public const string UsuarioDaSemente = "sistema";

    private readonly IMongoCollection<BsonDocument> _configuracao = (banco ?? throw new ArgumentNullException(nameof(banco)))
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
            await _configuracao.InsertOneAsync(
                new BsonDocument { ["_id"] = Secao, ["versao"] = 1L, ["valor"] = Documento(inicial), ["atualizadoEm"] = new BsonDateTime(agora.UtcDateTime) },
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }

        await GravarHistoricoAsync(1, null, inicial, UsuarioDaSemente, "valor inicial da configuração do serviço (Coletor:Fluxos)", "semente", agora, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> GravarAsync(MudancaDeConfiguracao mudanca, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mudanca);
        var nova = mudanca.VersaoLida + 1;
        var antes = await _configuracao.FindOneAndUpdateAsync(
            Filtro.Eq("_id", Secao) & Filtro.Eq("versao", mudanca.VersaoLida),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("versao", nova),
                Builders<BsonDocument>.Update.Set("valor", Documento(mudanca.Nova)),
                Builders<BsonDocument>.Update.Set("atualizadoEm", new BsonDateTime(agora.UtcDateTime))),
            new FindOneAndUpdateOptions<BsonDocument> { ReturnDocument = ReturnDocument.Before },
            cancellationToken).ConfigureAwait(false);
        if (antes is null)
        {
            return false;
        }

        var valorAntes = Ler(antes["valor"].AsBsonDocument);
        try
        {
            await GravarHistoricoAsync(nova, valorAntes, mudanca.Nova, mudanca.Usuario!, mudanca.Motivo!, mudanca.CorrelationId, agora, cancellationToken, mudanca.Perfil, mudanca.Aprovador, mudanca.PropostaId).ConfigureAwait(false);
        }
        catch
        {
            // Sem histórico, a mudança não vale: volta a versão anterior, se ninguém mudou depois (RN84).
            await _configuracao.UpdateOneAsync(
                Filtro.Eq("_id", Secao) & Filtro.Eq("versao", nova),
                Builders<BsonDocument>.Update.Combine(
                    Builders<BsonDocument>.Update.Set("versao", mudanca.VersaoLida),
                    Builders<BsonDocument>.Update.Set("valor", antes["valor"]),
                    Builders<BsonDocument>.Update.Set("atualizadoEm", antes["atualizadoEm"])),
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        return true;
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
