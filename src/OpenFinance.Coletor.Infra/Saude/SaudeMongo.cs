using System.Globalization;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Dominio.Saude;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Envio;

namespace OpenFinance.Coletor.Infra.Saude;

/// <summary>As coleções da saúde (data model da spec 007).</summary>
public static class ColecoesDaSaude
{
    public const string Instancias = "instancias";
    public const string Fotos = "fotos_de_saude";
    public const string Alertas = "alertas";
    public const string Transmissoras = "transmissoras";

    public static readonly TimeSpan RetencaoDosSinais = TimeSpan.FromHours(24);
    public static readonly TimeSpan RetencaoDasFotos = TimeSpan.FromDays(30);
    public static readonly TimeSpan RetencaoDosAlertas = TimeSpan.FromDays(90);
    public static readonly TimeSpan RetencaoDaTravaDoMinuto = TimeSpan.FromHours(1);

    /// <summary>Cria os índices da saúde. Idempotente.</summary>
    public static async Task CriarIndicesAsync(IMongoDatabase banco, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(banco);
        await banco.GetCollection<BsonDocument>(Instancias).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(BsonDocument.Parse("{ ultimoSinalEm: 1 }"), new CreateIndexOptions { Name = "retencao", ExpireAfter = RetencaoDosSinais }),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        await banco.GetCollection<BsonDocument>(Fotos).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(BsonDocument.Parse("{ em: 1 }"), new CreateIndexOptions { Name = "retencao", ExpireAfter = RetencaoDasFotos }),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        await banco.GetCollection<BsonDocument>(Alertas).Indexes.CreateManyAsync(
            [
                new CreateIndexModel<BsonDocument>(BsonDocument.Parse("{ estado: 1, nivel: 1, abertoEm: -1 }"), new CreateIndexOptions { Name = "lista" }),
                new CreateIndexModel<BsonDocument>(
                    BsonDocument.Parse("{ tipo: 1, transmissora: 1 }"),
                    new CreateIndexOptions<BsonDocument> { Name = "um_aberto", Unique = true, PartialFilterExpression = BsonDocument.Parse("{ estado: 'aberto' }") }),
                new CreateIndexModel<BsonDocument>(BsonDocument.Parse("{ resolvidoEm: 1 }"), new CreateIndexOptions { Name = "retencao", ExpireAfter = RetencaoDosAlertas }),
            ],
            cancellationToken).ConfigureAwait(false);
        await banco.GetCollection<BsonDocument>(ColecoesDaColeta.Travas).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(BsonDocument.Parse("{ expiraEm: 1 }"), new CreateIndexOptions { Name = "expiracao", ExpireAfter = TimeSpan.Zero }),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    internal static DateTimeOffset? Data(BsonDocument documento, string campo) =>
        documento.TryGetValue(campo, out var valor) && valor.IsValidDateTime ? new DateTimeOffset(valor.ToUniversalTime(), TimeSpan.Zero) : null;

    internal static BsonValue Data(DateTimeOffset? valor) => valor is { } v ? new BsonDateTime(v.UtcDateTime) : BsonNull.Value;

    internal static bool ChaveRepetida(Exception erro) => erro switch
    {
        MongoWriteException escrita => escrita.WriteError.Category == ServerErrorCategory.DuplicateKey,
        MongoCommandException comando => comando.Code == 11000,
        _ => false,
    };
}

/// <summary>O sinal de vida na coleção <c>instancias</c> (RN80, research R2).</summary>
public sealed class InstanciasMongo(IMongoDatabase banco) : IInstancias
{
    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco))).GetCollection<BsonDocument>(ColecoesDaSaude.Instancias);

    public Task GravarSinalAsync(SinalDeVida sinal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sinal);
        var u = Builders<BsonDocument>.Update;
        return _colecao.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", sinal.Instancia),
            u.Combine(
                u.Set("host", sinal.Host),
                u.Set("papeis", new BsonArray(sinal.Papeis)),
                u.Set("iniciadaEm", new BsonDateTime(sinal.IniciadaEm.UtcDateTime)),
                u.Set("ultimoSinalEm", new BsonDateTime(sinal.Em.UtcDateTime)),
                u.Set("ultimoCicloEm", ColecoesDaSaude.Data(sinal.UltimoCicloEm)),
                u.SetOnInsert("paradaEm", BsonNull.Value)),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
    }

    public Task MarcarParadaAsync(string instancia, DateTimeOffset em, CancellationToken cancellationToken) =>
        _colecao.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", instancia),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("paradaEm", new BsonDateTime(em.UtcDateTime)),
                Builders<BsonDocument>.Update.Set("ultimoSinalEm", new BsonDateTime(em.UtcDateTime))),
            cancellationToken: cancellationToken);

    public async Task<IReadOnlyList<Instancia>> ListarAsync(CancellationToken cancellationToken)
    {
        var documentos = await _colecao.Find(FilterDefinition<BsonDocument>.Empty).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).ToListAsync(cancellationToken).ConfigureAwait(false);
        return documentos.Select(d => new Instancia(
            d["_id"].AsString,
            d.GetValue("host", string.Empty).AsString,
            d.TryGetValue("papeis", out var papeis) && papeis.IsBsonArray ? papeis.AsBsonArray.Select(p => p.AsString).ToList() : [],
            ColecoesDaSaude.Data(d, "iniciadaEm") ?? DateTimeOffset.MinValue,
            ColecoesDaSaude.Data(d, "ultimoSinalEm") ?? DateTimeOffset.MinValue,
            ColecoesDaSaude.Data(d, "ultimoCicloEm"),
            ColecoesDaSaude.Data(d, "paradaEm"))).ToList();
    }
}

/// <summary>A agregação dos fluxos por transmissora, o buffer durável e os nomes das transmissoras (research R6).</summary>
public sealed class LeituraDaSaudeMongo(IMongoDatabase banco) : ILeituraDaSaude
{
    private readonly IMongoDatabase _banco = banco ?? throw new ArgumentNullException(nameof(banco));

    public async Task<IReadOnlyList<FluxosDaTransmissora>> FluxosPorTransmissoraAsync(DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var agoraBson = new BsonDateTime(agora.UtcDateTime);
        var naFila = CondicoesDosFluxos.NaFila(agoraBson);
        var grupos = await _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).Aggregate()
            .Group(new BsonDocument
            {
                ["_id"] = "$transmissora",
                ["total"] = new BsonDocument("$sum", 1),
                ["vencidos"] = CondicoesDosFluxos.Contar(naFila),
                ["maisAntigo"] = CondicoesDosFluxos.MaisAntigo(naFila),
                ["emQuarentena"] = CondicoesDosFluxos.Contar(CondicoesDosFluxos.Igual("$estado", EstadosDoFluxo.EmQuarentena)),
                ["bloqueados"] = CondicoesDosFluxos.Contar(CondicoesDosFluxos.Igual("$estado", EstadosDoFluxo.Bloqueado)),
            })
            .Sort(new BsonDocument("_id", 1))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return grupos.Select(g => new FluxosDaTransmissora(
            g["_id"].AsString,
            g["vencidos"].ToInt64(),
            ColecoesDaSaude.Data(g, "maisAntigo"),
            g["emQuarentena"].ToInt64(),
            g["bloqueados"].ToInt64(),
            g["total"].ToInt64())).ToList();
    }

    public async Task<EstadoDoBuffer> BufferAsync(CancellationToken cancellationToken)
    {
        var colecao = _banco.GetCollection<BsonDocument>(BufferDuravelMongo.ColecaoDoBuffer);
        var tamanho = await colecao.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (tamanho == 0)
        {
            return new EstadoDoBuffer(0, null);
        }

        var maisAntigo = await colecao.Find(FilterDefinition<BsonDocument>.Empty)
            .Sort(Builders<BsonDocument>.Sort.Ascending("gravadoEm"))
            .Project(Builders<BsonDocument>.Projection.Include("gravadoEm"))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return new EstadoDoBuffer(tamanho, maisAntigo is null ? null : ColecoesDaSaude.Data(maisAntigo, "gravadoEm"));
    }

    public async Task<IReadOnlyDictionary<string, string>> NomesDasTransmissorasAsync(CancellationToken cancellationToken)
    {
        var documentos = await _banco.GetCollection<BsonDocument>(ColecoesDaSaude.Transmissoras)
            .Find(Builders<BsonDocument>.Filter.Type("nome", BsonType.String))
            .Project(Builders<BsonDocument>.Projection.Include("nome"))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return documentos.ToDictionary(d => d["_id"].ToString()!, d => d["nome"].AsString, StringComparer.Ordinal);
    }

}

/// <summary>As fotos do minuto e a trava de uso único em <c>travas</c> (research R3, R4).</summary>
public sealed class FotosMongo(IMongoDatabase banco) : IFotosDeSaude
{
    private readonly IMongoCollection<BsonDocument> _fotos = (banco ?? throw new ArgumentNullException(nameof(banco))).GetCollection<BsonDocument>(ColecoesDaSaude.Fotos);
    private readonly IMongoCollection<BsonDocument> _travas = banco.WithWriteConcern(WriteConcern.WMajority).GetCollection<BsonDocument>(ColecoesDaColeta.Travas);

    public static string NomeDaTrava(DateTimeOffset minuto) => "saude:" + minuto.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);

    public async Task<bool> PegarMinutoAsync(DateTimeOffset minuto, string dono, CancellationToken cancellationToken)
    {
        try
        {
            await _travas.InsertOneAsync(
                new BsonDocument
                {
                    ["_id"] = NomeDaTrava(minuto),
                    ["dono"] = dono,
                    ["expiraEm"] = new BsonDateTime((minuto + ColecoesDaSaude.RetencaoDaTravaDoMinuto).UtcDateTime),
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (MongoException erro) when (ColecoesDaSaude.ChaveRepetida(erro))
        {
            return false;
        }
    }

    public Task GravarAsync(FotoDeSaude foto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(foto);
        var em = new BsonDateTime(foto.Em.UtcDateTime);
        var documento = new BsonDocument
        {
            ["_id"] = em,
            ["em"] = em,
            ["transmissoras"] = new BsonArray(foto.Transmissoras.Select(t => new BsonDocument
            {
                ["organisationId"] = t.OrganisationId,
                ["vencidos"] = t.Vencidos,
                ["maisAntigoEm"] = ColecoesDaSaude.Data(t.MaisAntigoEm),
                ["coletas"] = t.Coletas,
            })),
            ["buffer"] = new BsonDocument
            {
                ["tamanho"] = foto.BufferTamanho,
                ["idadeMaisAntigoSegundos"] = foto.BufferIdadeSegundos,
                ["descartes"] = foto.BufferDescartes,
            },
        };
        return _fotos.ReplaceOneAsync(Builders<BsonDocument>.Filter.Eq("_id", em), documento, new ReplaceOptions { IsUpsert = true }, cancellationToken);
    }

    public async Task<IReadOnlyList<FotoDeSaude>> LerAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var f = Builders<BsonDocument>.Filter;
        var documentos = await _fotos
            .Find(f.Gte("em", new BsonDateTime(de.UtcDateTime)) & f.Lt("em", new BsonDateTime(ate.UtcDateTime)))
            .Sort(Builders<BsonDocument>.Sort.Ascending("em"))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return documentos.Select(d =>
        {
            var buffer = d["buffer"].AsBsonDocument;
            return new FotoDeSaude(
                ColecoesDaSaude.Data(d, "em")!.Value,
                d["transmissoras"].AsBsonArray.Select(t => t.AsBsonDocument).Select(t => new FotoDaTransmissora(
                    t["organisationId"].AsString,
                    t["vencidos"].ToInt64(),
                    ColecoesDaSaude.Data(t, "maisAntigoEm"),
                    t["coletas"].ToInt64())).ToList(),
                buffer["tamanho"].ToInt64(),
                buffer["idadeMaisAntigoSegundos"].ToInt64(),
                buffer["descartes"].ToInt64());
        }).ToList();
    }
}

/// <summary>Os alertas, com um só aberto por tipo e transmissora garantido pelo índice único parcial (research R5).</summary>
public sealed class AlertasMongo(IMongoDatabase banco) : IAlertas
{
    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .WithWriteConcern(WriteConcern.WMajority)
        .GetCollection<BsonDocument>(ColecoesDaSaude.Alertas);

    public async Task<MudancasDeAlertas> AplicarAsync(IReadOnlyList<AlertaDesejado> desejados, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(desejados);
        var abertos = await ListarAsync(EstadosDoAlerta.Aberto, null, int.MaxValue, cancellationToken).ConfigureAwait(false);
        var abertosPorChave = abertos.ToDictionary(a => (a.Tipo, a.Transmissora));
        var novos = new List<Alerta>();
        foreach (var desejado in desejados.Where(d => !abertosPorChave.ContainsKey((d.Tipo, d.Transmissora))))
        {
            var alerta = new Alerta(Guid.NewGuid().ToString("D"), desejado.Tipo, desejado.Nivel, EstadosDoAlerta.Aberto, desejado.Transmissora, desejado.Detalhe, agora, null);
            try
            {
                await _colecao.InsertOneAsync(Documento(alerta), cancellationToken: cancellationToken).ConfigureAwait(false);
                novos.Add(alerta);
            }
            catch (MongoException erro) when (ColecoesDaSaude.ChaveRepetida(erro))
            {
                // Outra instância abriu o mesmo alerta: ele já está aberto.
            }
        }

        var chavesDesejadas = desejados.Select(d => (d.Tipo, d.Transmissora)).ToHashSet();
        var resolvidos = new List<Alerta>();
        foreach (var aberto in abertos.Where(a => !chavesDesejadas.Contains((a.Tipo, a.Transmissora))))
        {
            var resultado = await _colecao.UpdateOneAsync(
                Builders<BsonDocument>.Filter.Eq("_id", aberto.AlertaId) & Builders<BsonDocument>.Filter.Eq("estado", EstadosDoAlerta.Aberto),
                Builders<BsonDocument>.Update.Combine(
                    Builders<BsonDocument>.Update.Set("estado", EstadosDoAlerta.Resolvido),
                    Builders<BsonDocument>.Update.Set("resolvidoEm", new BsonDateTime(agora.UtcDateTime))),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (resultado.ModifiedCount == 1)
            {
                resolvidos.Add(aberto with { Estado = EstadosDoAlerta.Resolvido, ResolvidoEm = agora });
            }
        }

        return new MudancasDeAlertas(novos, resolvidos);
    }

    public async Task<IReadOnlyList<Alerta>> ListarAsync(string? estado, string? nivel, int teto, CancellationToken cancellationToken)
    {
        var f = Builders<BsonDocument>.Filter;
        var filtro = f.Empty;
        if (estado is not null)
        {
            filtro &= f.Eq("estado", estado);
        }

        if (nivel is not null)
        {
            filtro &= f.Eq("nivel", nivel);
        }

        var documentos = await _colecao.Find(filtro).Sort(Builders<BsonDocument>.Sort.Descending("abertoEm")).Limit(teto).ToListAsync(cancellationToken).ConfigureAwait(false);
        return documentos.Select(d => new Alerta(
            d["_id"].AsString,
            d["tipo"].AsString,
            d["nivel"].AsString,
            d["estado"].AsString,
            d["transmissora"].IsBsonNull ? null : d["transmissora"].AsString,
            d["detalhe"].AsString,
            ColecoesDaSaude.Data(d, "abertoEm")!.Value,
            ColecoesDaSaude.Data(d, "resolvidoEm"))).ToList();
    }

    private static BsonDocument Documento(Alerta alerta) => new()
    {
        ["_id"] = alerta.AlertaId,
        ["tipo"] = alerta.Tipo,
        ["nivel"] = alerta.Nivel,
        ["estado"] = alerta.Estado,
        ["transmissora"] = (BsonValue?)alerta.Transmissora ?? BsonNull.Value,
        ["detalhe"] = alerta.Detalhe,
        ["abertoEm"] = new BsonDateTime(alerta.AbertoEm.UtcDateTime),
        ["resolvidoEm"] = BsonNull.Value,
    };
}

/// <summary>As condições sobre os fluxos usadas nas agregações da saúde e do resumo (RN81, RN94).</summary>
internal static class CondicoesDosFluxos
{
    /// <summary>A mesma fila do claim e da contagem periódica (spec 004): ativo, consentimento e recurso valendo, vencido.</summary>
    public static BsonDocument NaFila(BsonDateTime agora) => new("$and", new BsonArray
    {
        Igual("$estado", EstadosDoFluxo.Ativo),
        Igual("$consentimentoAutorizado", true),
        Igual("$recursoDisponivel", true),
        new BsonDocument("$or", new BsonArray
        {
            Igual(new BsonDocument("$ifNull", new BsonArray { "$expiraEm", BsonNull.Value }), BsonNull.Value),
            new BsonDocument("$gt", new BsonArray { "$expiraEm", agora }),
        }),
        new BsonDocument("$lte", new BsonArray { "$proximoVencimento", agora }),
    });

    public static BsonDocument MaisAntigo(BsonDocument naFila) =>
        new("$min", new BsonDocument("$cond", new BsonArray { naFila, "$proximoVencimento", BsonNull.Value }));

    public static BsonDocument Igual(BsonValue campo, BsonValue valor) => new("$eq", new BsonArray { campo, valor });

    public static BsonDocument Contar(BsonDocument condicao) => new("$sum", new BsonDocument("$cond", new BsonArray { condicao, 1, 0 }));
}
