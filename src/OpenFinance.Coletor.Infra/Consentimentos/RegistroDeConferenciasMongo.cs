using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Consentimentos;

/// <summary>As rodadas da conferência na coleção <c>conferencias</c> (data-model, research R8).</summary>
public sealed class RegistroDeConferenciasMongo(IMongoDatabase banco) : IRegistroDeConferencias
{
    public const string EmAndamento = "em_andamento";
    public const string Ok = "ok";
    public const string Falha = "falha";

    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .WithWriteConcern(WriteConcern.WMajority)
        .GetCollection<BsonDocument>(ColecoesDaColeta.Conferencias);

    public async Task<string> IniciarAsync(DecisaoDaConferencia decisao, string instancia, DateTimeOffset inicio, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decisao);
        var id = ObjectId.GenerateNewId();
        await _colecao.InsertOneAsync(
            new BsonDocument
            {
                ["_id"] = id,
                ["tipo"] = decisao.Tipo == TipoDeConferencia.Inteira ? "inteira" : "mudancas",
                ["motivo"] = decisao.Motivo is { } motivo ? motivo : BsonNull.Value,
                ["atualizadoDesde"] = decisao.AtualizadoDesde is { } desde ? new BsonDateTime(desde.UtcDateTime) : BsonNull.Value,
                ["inicio"] = new BsonDateTime(inicio.UtcDateTime),
                ["resultado"] = EmAndamento,
                ["instancia"] = instancia,
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return id.ToString();
    }

    public async Task ConcluirAsync(string id, bool sucesso, ContagemDaConferencia contagem, DateTimeOffset fim, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contagem);
        var u = Builders<BsonDocument>.Update;
        await _colecao.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", ObjectId.Parse(id)),
            u.Combine(
                u.Set("resultado", sucesso ? Ok : Falha),
                u.Set("fim", new BsonDateTime(fim.UtcDateTime)),
                u.Set("paginas", contagem.Paginas),
                u.Set("lidos", contagem.Lidos),
                u.Set("gravados", contagem.Gravados),
                u.Set("invalidos", contagem.Invalidos),
                u.Set("ausentes", contagem.Ausentes)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<(DateTimeOffset? Ultima, DateTimeOffset? UltimaInteira)> SituacaoAsync(CancellationToken cancellationToken)
    {
        var filtro = Builders<BsonDocument>.Filter;
        var ultima = await InicioAsync(filtro.Eq("resultado", Ok), cancellationToken).ConfigureAwait(false);
        var inteira = await InicioAsync(filtro.Eq("resultado", Ok) & filtro.Eq("tipo", "inteira"), cancellationToken).ConfigureAwait(false);
        return (ultima, inteira);
    }

    private async Task<DateTimeOffset?> InicioAsync(FilterDefinition<BsonDocument> filtro, CancellationToken cancellationToken)
    {
        var documento = await _colecao.Find(filtro)
            .Sort(Builders<BsonDocument>.Sort.Descending("inicio"))
            .Limit(1)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null ? null : new DateTimeOffset(documento["inicio"].ToUniversalTime());
    }
}
