using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Saude;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>
/// A lista dos fluxos por <c>_id</c>, com o índice <c>lista</c> quando há estado, ou pela próxima coleta, com o índice
/// <c>agenda</c>; e o resumo por transmissora numa agregação só, com a mesma fila da saúde (RN94, research R3 a R5 da
/// spec 009).
/// </summary>
public sealed class ListaDeFluxosMongo(IMongoDatabase banco) : IListaDeFluxos, ILeituraDaUltimaFalha, IFluxosComFalha
{
    private static readonly string[] TodosOsEstados =
        [EstadosDoFluxo.Ativo, EstadosDoFluxo.Desligado, EstadosDoFluxo.EmQuarentena, EstadosDoFluxo.Bloqueado];

    private readonly IMongoDatabase _banco = banco ?? throw new ArgumentNullException(nameof(banco));

    private IMongoCollection<BsonDocument> Fluxos => _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);

    public async Task<Pagina<FluxoConsultado>> ListarAsync(PedidoDaListaDeFluxos pedido, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var f = Builders<BsonDocument>.Filter;
        var filtro = FilterDefinition<BsonDocument>.Empty;
        if (pedido.Estado is { Length: > 0 } estado)
        {
            filtro &= f.Eq("estado", estado);
        }
        else if (pedido.PelaProximaColeta)
        {
            // Os quatro estados em $in deixam o índice agenda servir a ordem também sem estado (merge sort).
            filtro &= f.In("estado", TodosOsEstados);
        }

        filtro &= Igual("transmissora", pedido.Transmissora) & Igual("familia", pedido.Familia)
            & Igual("consentId", pedido.ConsentId) & Igual("resourceId", pedido.ResourceId)
            & Igual("fluxo", pedido.Fluxo) & Igual("ultimoDesfecho", pedido.Desfecho) & Igual("ultimoCodigoDeErro", pedido.Codigo);
        if (pedido.ComFalha)
        {
            // O último desfecho gravado e sem sucesso (RN95).
            filtro &= f.Type("ultimoDesfecho", BsonType.String) & f.Ne("ultimoDesfecho", "sucesso");
        }

        if (pedido.Atrasados)
        {
            filtro &= f.Eq("estado", EstadosDoFluxo.Ativo) & f.Lt("proximoVencimento", new BsonDateTime(agora.UtcDateTime));
        }

        SortDefinition<BsonDocument> ordem;
        if (pedido.PelaUltimaFalha)
        {
            if (depoisDe is not null)
            {
                filtro &= DepoisDaUltimaFalha(PosicaoNaAgenda.Ler(depoisDe));
            }

            ordem = Builders<BsonDocument>.Sort.Descending("ultimaFalhaEm").Ascending("_id");
        }
        else if (pedido.PelaProximaColeta)
        {
            if (depoisDe is not null)
            {
                filtro &= DepoisDaPosicao(PosicaoNaAgenda.Ler(depoisDe));
            }

            ordem = Builders<BsonDocument>.Sort.Ascending("proximoVencimento").Ascending("_id");
        }
        else
        {
            if (depoisDe is not null)
            {
                filtro &= f.Gt("_id", depoisDe);
            }

            ordem = Builders<BsonDocument>.Sort.Ascending("_id");
        }

        var documentos = await Fluxos.Find(filtro).Sort(ordem).Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var itens = documentos.Take(limite).Select(d => ConsultaDeConsentimentosMongo.FluxoDe(d, agora)).ToList();
        var proxima = documentos.Count <= limite
            ? null
            : pedido.PelaUltimaFalha ? new PosicaoNaAgenda(itens[^1].UltimaFalhaEm, itens[^1].FluxoId).Chave()
            : pedido.PelaProximaColeta ? new PosicaoNaAgenda(itens[^1].ProximoVencimento, itens[^1].FluxoId).Chave() : itens[^1].FluxoId;
        return new Pagina<FluxoConsultado>(itens, proxima);
    }

    public async Task<FluxoComUltimaFalha?> ObterAsync(string fluxoId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var documento = await Fluxos.Find(Builders<BsonDocument>.Filter.Eq("_id", fluxoId)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null
            ? null
            : new FluxoComUltimaFalha(ConsultaDeConsentimentosMongo.FluxoDe(documento, agora), UltimaFalhaDe(documento));
    }

    /// <summary>Os fluxos pelo último desfecho sem sucesso, numa agregação só (RN95).</summary>
    public async Task<IReadOnlyList<FluxosComFalha>> ContarAsync(string? transmissora, CancellationToken cancellationToken)
    {
        var f = Builders<BsonDocument>.Filter;
        var filtro = f.Type("ultimoDesfecho", BsonType.String) & f.Ne("ultimoDesfecho", "sucesso") & Igual("transmissora", transmissora);
        var grupos = await Fluxos.Aggregate()
            .Match(filtro)
            .Group(new BsonDocument
            {
                ["_id"] = new BsonDocument
                {
                    ["transmissora"] = "$transmissora",
                    ["familia"] = "$familia",
                    ["fluxo"] = "$fluxo",
                    ["desfecho"] = "$ultimoDesfecho",
                    ["codigo"] = "$ultimoCodigoDeErro",
                },
                ["n"] = new BsonDocument("$sum", 1),
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return grupos.Select(g =>
        {
            var chave = g["_id"].AsBsonDocument;
            return new FluxosComFalha(Texto(chave, "transmissora"), Texto(chave, "familia"), Texto(chave, "fluxo"), Texto(chave, "desfecho"), JsonBson.Texto(chave, "codigo"), g["n"].ToInt64());
        }).ToList();
    }

    private static OpenFinance.Coletor.Dominio.Coleta.UltimaFalha? UltimaFalhaDe(BsonDocument documento) =>
        OpenFinance.Coletor.Infra.Fluxos.DocumentoDaFalha.De(documento);

    private static FilterDefinition<BsonDocument> Igual(string campo, string? valor) =>
        valor is { Length: > 0 } ? Builders<BsonDocument>.Filter.Eq(campo, valor) : FilterDefinition<BsonDocument>.Empty;

    /// <summary>Os fluxos depois da posição, na ordem <c>ultimaFalhaEm</c> decrescente e <c>_id</c>; o fluxo sem falha vem no fim.</summary>
    private static FilterDefinition<BsonDocument> DepoisDaUltimaFalha(PosicaoNaAgenda posicao)
    {
        var f = Builders<BsonDocument>.Filter;
        var semFalha = f.Not(f.Type("ultimaFalhaEm", BsonType.DateTime));
        if (posicao.ProximoVencimento is { } falha)
        {
            var em = new BsonDateTime(falha.UtcDateTime);
            return f.Lt("ultimaFalhaEm", em) | (f.Eq("ultimaFalhaEm", em) & f.Gt("_id", posicao.FluxoId)) | semFalha;
        }

        return semFalha & f.Gt("_id", posicao.FluxoId);
    }

    /// <summary>Os fluxos depois da posição, na ordem <c>proximoVencimento</c> e <c>_id</c>; o nulo vem antes das datas.</summary>
    private static FilterDefinition<BsonDocument> DepoisDaPosicao(PosicaoNaAgenda posicao)
    {
        var f = Builders<BsonDocument>.Filter;
        if (posicao.ProximoVencimento is { } vencimento)
        {
            var em = new BsonDateTime(vencimento.UtcDateTime);
            return f.Gt("proximoVencimento", em) | (f.Eq("proximoVencimento", em) & f.Gt("_id", posicao.FluxoId));
        }

        return f.Type("proximoVencimento", BsonType.DateTime) | (f.Eq("proximoVencimento", BsonNull.Value) & f.Gt("_id", posicao.FluxoId));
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
