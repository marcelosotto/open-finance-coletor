using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>A lista dos fluxos parados, no índice <c>fora_de_acao</c> da spec 006, por <c>_id</c>.</summary>
public sealed class FluxosParadosMongo(IMongoDatabase banco) : IFluxosParados
{
    private readonly IMongoCollection<BsonDocument> _fluxos = (banco ?? throw new ArgumentNullException(nameof(banco))).GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);

    public async Task<Pagina<FluxoConsultado>> ListarAsync(string estado, string? transmissora, string? familia, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var f = Builders<BsonDocument>.Filter;
        var filtro = f.Eq("estado", estado);
        if (transmissora is { Length: > 0 })
        {
            filtro &= f.Eq("transmissora", transmissora);
        }

        if (familia is { Length: > 0 })
        {
            filtro &= f.Eq("familia", familia);
        }

        if (depoisDe is not null)
        {
            filtro &= f.Gt("_id", depoisDe);
        }

        var documentos = await _fluxos.Find(filtro).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var itens = documentos.Take(limite).Select(d => ConsultaDeConsentimentosMongo.FluxoDe(d, agora)).ToList();
        return new Pagina<FluxoConsultado>(itens, documentos.Count > limite ? itens[^1].FluxoId : null);
    }
}
