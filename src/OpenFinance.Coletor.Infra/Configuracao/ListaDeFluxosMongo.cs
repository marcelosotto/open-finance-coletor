using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Saude;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>
/// A lista dos fluxos por <c>_id</c>, com o índice <c>lista</c> quando há estado, e o resumo por transmissora numa
/// agregação só, com a mesma fila da saúde (RN94, research R3 a R5 da spec 009).
/// </summary>
public sealed class ListaDeFluxosMongo(IMongoDatabase banco) : IListaDeFluxos
{
    private readonly IMongoDatabase _banco = banco ?? throw new ArgumentNullException(nameof(banco));

    private IMongoCollection<BsonDocument> Fluxos => _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);

    public async Task<Pagina<FluxoConsultado>> ListarAsync(string? estado, string? transmissora, string? familia, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var f = Builders<BsonDocument>.Filter;
        var filtro = FilterDefinition<BsonDocument>.Empty;
        if (estado is { Length: > 0 })
        {
            filtro &= f.Eq("estado", estado);
        }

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

        var documentos = await Fluxos.Find(filtro).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var itens = documentos.Take(limite).Select(d => ConsultaDeConsentimentosMongo.FluxoDe(d, agora)).ToList();
        return new Pagina<FluxoConsultado>(itens, documentos.Count > limite ? itens[^1].FluxoId : null);
    }

    public async Task<ResumoDosFluxos> ResumirAsync(DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var naFila = CondicoesDosFluxos.NaFila(new BsonDateTime(agora.UtcDateTime));
        BsonDocument NoEstado(string estado) => CondicoesDosFluxos.Contar(CondicoesDosFluxos.Igual("$estado", estado));
        var grupos = await Fluxos.Aggregate()
            .Group(new BsonDocument
            {
                ["_id"] = new BsonDocument { ["transmissora"] = "$transmissora", ["familia"] = "$familia" },
                ["total"] = new BsonDocument("$sum", 1),
                ["ativos"] = NoEstado(EstadosDoFluxo.Ativo),
                ["desligados"] = NoEstado(EstadosDoFluxo.Desligado),
                ["emQuarentena"] = NoEstado(EstadosDoFluxo.EmQuarentena),
                ["bloqueados"] = NoEstado(EstadosDoFluxo.Bloqueado),
                ["vencidos"] = CondicoesDosFluxos.Contar(naFila),
                ["maisAntigo"] = CondicoesDosFluxos.MaisAntigo(naFila),
                ["ultimaColeta"] = new BsonDocument("$max", "$ultimaExecucaoEm"),
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var cadastros = await _banco.GetCollection<BsonDocument>(ColecoesDaSaude.Transmissoras)
            .Find(FilterDefinition<BsonDocument>.Empty)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return ResumoDosFluxosCalculo.Montar(
            grupos.Select(Grupo),
            cadastros.Select(c => new CadastroDaTransmissora(
                c["_id"].ToString()!,
                JsonBson.Texto(c, "nome") ?? c["_id"].ToString()!,
                c.GetValue("ativa", true).ToBoolean())),
            agora);
    }

    private static GrupoDeFluxos Grupo(BsonDocument g)
    {
        var chave = g["_id"].AsBsonDocument;
        return new GrupoDeFluxos(
            Texto(chave, "transmissora"),
            Texto(chave, "familia"),
            new ContagemDeFluxos(
                g["total"].ToInt64(),
                g["ativos"].ToInt64(),
                g["desligados"].ToInt64(),
                g["emQuarentena"].ToInt64(),
                g["bloqueados"].ToInt64(),
                g["vencidos"].ToInt64()),
            ColecoesDaSaude.Data(g, "maisAntigo"),
            ColecoesDaSaude.Data(g, "ultimaColeta"));
    }

    private static string Texto(BsonDocument documento, string campo) => JsonBson.Texto(documento, campo) ?? string.Empty;
}
