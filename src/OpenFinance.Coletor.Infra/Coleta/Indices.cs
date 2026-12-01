using MongoDB.Bson;
using MongoDB.Driver;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>Os nomes das coleções da coleta ativa (data-model da spec 004).</summary>
public static class ColecoesDaColeta
{
    public const string Consentimentos = "consentimentos";
    public const string Fluxos = "fluxos";
    public const string Conferencias = "conferencias";
    public const string Travas = "travas";
    public const string Auditoria = "auditoria";
    public const string Configuracao = "configuracao";
    public const string Historico = "historico";
}

/// <summary>Cria os índices das coleções da coleta. É idempotente: roda em toda subida do papel <c>coleta</c>.</summary>
public static class Indices
{
    public static readonly TimeSpan RetencaoDasConferencias = TimeSpan.FromDays(30);

    public static async Task CriarAsync(IMongoDatabase banco, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(banco);
        var consentimentos = banco.GetCollection<BsonDocument>(ColecoesDaColeta.Consentimentos);
        await consentimentos.Indexes.CreateManyAsync(
            [
                Indice("{ documentHash: 1, versaoDaChave: 1 }", "pseudonimo"),
                Indice("{ 'contas.accountHash': 1 }", "contas"),
                Indice("{ estado: 1, conferidoEm: 1 }", "ausentes"),
                Indice("{ 'recursos.tipo': 1, _id: 1 }", "recursos"),
            ],
            cancellationToken).ConfigureAwait(false);

        var fluxos = banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);
        var foraDeAcao = BsonDocument.Parse("{ estado: { $in: ['bloqueado', 'em_quarentena'] } }");
        var vencivel = BsonDocument.Parse("{ estado: { $in: ['ativo', 'desligado'] } }");
        await fluxos.Indexes.CreateManyAsync(
            [
                Indice("{ transmissora: 1, proximoVencimento: 1 }", "claim"),
                Indice("{ consentId: 1 }", "consentimento"),
                Indice("{ familia: 1, fluxo: 1, estado: 1 }", "configuracao"),
                Indice("{ estado: 1, _id: 1 }", "lista"),
                Indice("{ estado: 1, proximoVencimento: 1, _id: 1 }", "agenda"),
                new CreateIndexModel<BsonDocument>(
                    BsonDocument.Parse("{ estado: 1, transmissora: 1 }"),
                    new CreateIndexOptions<BsonDocument> { Name = "fora_de_acao", PartialFilterExpression = foraDeAcao }),
                new CreateIndexModel<BsonDocument>(
                    BsonDocument.Parse("{ expiraEm: 1 }"),
                    new CreateIndexOptions<BsonDocument> { Name = "vencimento_do_consentimento", PartialFilterExpression = vencivel }),
            ],
            cancellationToken).ConfigureAwait(false);

        var conferencias = banco.GetCollection<BsonDocument>(ColecoesDaColeta.Conferencias);
        await conferencias.Indexes.CreateManyAsync(
            [
                Indice("{ resultado: 1, tipo: 1, inicio: -1 }", "situacao"),
                new CreateIndexModel<BsonDocument>(
                    BsonDocument.Parse("{ inicio: 1 }"),
                    new CreateIndexOptions { Name = "retencao", ExpireAfter = RetencaoDasConferencias }),
            ],
            cancellationToken).ConfigureAwait(false);

        await CriarDaOperacaoAsync(banco, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Os índices da operação: auditoria e histórico (spec 006).</summary>
    public static async Task CriarDaOperacaoAsync(IMongoDatabase banco, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(banco);
        await banco.GetCollection<BsonDocument>(ColecoesDaColeta.Auditoria).Indexes
            .CreateOneAsync(Indice("{ fluxoId: 1, em: -1 }", "fluxo"), cancellationToken: cancellationToken).ConfigureAwait(false);
        await banco.GetCollection<BsonDocument>(ColecoesDaColeta.Historico).Indexes
            .CreateOneAsync(Indice("{ secao: 1, em: -1 }", "secao"), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static CreateIndexModel<BsonDocument> Indice(string chaves, string nome) =>
        new(BsonDocument.Parse(chaves), new CreateIndexOptions { Name = nome });
}
