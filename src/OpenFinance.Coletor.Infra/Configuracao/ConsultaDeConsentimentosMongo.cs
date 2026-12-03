using System.Globalization;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>
/// A consulta de consentimentos (UC16, research R4): pelo par pseudônimo e versão da chave, pela conta ou pelo
/// <c>consentId</c>, nos índices da spec 004. Os fluxos vêm por <c>consentId</c> e os nomes de <c>transmissoras</c>.
/// </summary>
public sealed class ConsultaDeConsentimentosMongo(IMongoDatabase banco) : IConsultaDeConsentimentos
{
    private readonly IMongoCollection<BsonDocument> _consentimentos = (banco ?? throw new ArgumentNullException(nameof(banco))).GetCollection<BsonDocument>(ColecoesDaColeta.Consentimentos);
    private readonly IMongoCollection<BsonDocument> _fluxos = banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);
    private readonly IMongoCollection<BsonDocument> _transmissoras = banco.GetCollection<BsonDocument>(TransmissorasMongo.Colecao);

    private static FilterDefinitionBuilder<BsonDocument> Filtro => Builders<BsonDocument>.Filter;

    public async Task<Pagina<ConsentimentoConsultado>> ConsultarAsync(CriterioDaConsulta criterio, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criterio);
        var filtro = Criterio(criterio);
        if (depoisDe is not null)
        {
            filtro &= Filtro.Gt("_id", depoisDe);
        }

        var documentos = await _consentimentos.Find(filtro).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var pagina = documentos.Take(limite).ToList();
        if (pagina.Count == 0)
        {
            return new Pagina<ConsentimentoConsultado>([], null);
        }

        var ids = pagina.ConvertAll(d => d["_id"].AsString);
        var fluxos = (await _fluxos.Find(Filtro.In("consentId", ids)).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(f => f["consentId"].AsString, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(f => Fluxo(f, agora)).ToList(), StringComparer.Ordinal);
        var orgs = pagina.Select(d => JsonBson.Texto(d, "serverOrgId") ?? string.Empty).Distinct(StringComparer.Ordinal).ToList();
        var nomes = (await _transmissoras.Find(Filtro.In("_id", orgs)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(t => t["_id"].AsString, t => JsonBson.Texto(t, "nome") ?? t["_id"].AsString, StringComparer.OrdinalIgnoreCase);

        var itens = pagina.ConvertAll(d =>
        {
            var org = JsonBson.Texto(d, "serverOrgId") ?? string.Empty;
            var rejeicao = d.GetValue("rejection", BsonNull.Value) is { IsBsonDocument: true } r
                ? new RejeicaoConsultada(JsonBson.Texto(r.AsBsonDocument, "rejectedBy"), JsonBson.Texto(r.AsBsonDocument, "reasonCode"))
                : null;
            var recursos = d.GetValue("recursos", BsonNull.Value) is { IsBsonArray: true } lista
                ? lista.AsBsonArray.Where(x => x.IsBsonDocument).Select(x => x.AsBsonDocument)
                    .Select(x => new RecursoConsultado(JsonBson.Texto(x, "resourceId") ?? string.Empty, JsonBson.Texto(x, "tipo") ?? string.Empty, JsonBson.Texto(x, "status") ?? string.Empty))
                    .ToList()
                : [];
            return new ConsentimentoConsultado(
                d["_id"].AsString,
                org,
                nomes.GetValueOrDefault(org) ?? org,
                JsonBson.Texto(d, "estado") ?? string.Empty,
                d.GetValue("permissoes", new BsonArray()).AsBsonArray.Select(p => p.AsString).ToList(),
                d.GetValue("atualizadoEm", BsonNull.Value).IsValidDateTime ? JsonBson.Data(d["atualizadoEm"]) : null,
                rejeicao,
                recursos,
                fluxos.GetValueOrDefault(d["_id"].AsString) ?? []);
        });
        return new Pagina<ConsentimentoConsultado>(itens, documentos.Count > limite ? itens[^1].ConsentId : null);
    }

    private static FilterDefinition<BsonDocument> Criterio(CriterioDaConsulta criterio)
    {
        if (criterio.ConsentId is { } consentId)
        {
            return Filtro.Eq("_id", consentId);
        }

        if (criterio.Documentos is { Count: > 0 } documentos)
        {
            return Filtro.Or(documentos.Select(h => Filtro.Eq("documentHash", h.Hash) & Filtro.Eq("versaoDaChave", h.Versao)));
        }

        if (criterio.Contas is { Count: > 0 } contas)
        {
            return Filtro.Or(contas.Select(h => Filtro.Eq("contas.accountHash", h.Hash) & Filtro.Eq("versaoDaChave", h.Versao)));
        }

        throw new ArgumentException("a consulta precisa de um critério.", nameof(criterio));
    }

    private static FluxoConsultado Fluxo(BsonDocument f, DateTimeOffset agora)
    {
        DateTimeOffset? Data(string campo) => f.GetValue(campo, BsonNull.Value) is { IsValidDateTime: true } v ? JsonBson.Data(v) : null;
        var proximo = Data("proximoVencimento");
        var coberta = Data("dataCoberta");
        var estado = JsonBson.Texto(f, "estado") ?? string.Empty;
        var atraso = estado == "ativo" && proximo is { } p && p < agora ? (int)Math.Min(int.MaxValue, (agora - p).TotalMinutes) : 0;
        return new FluxoConsultado(
            f["_id"].AsString,
            JsonBson.Texto(f, "transmissora") ?? string.Empty,
            JsonBson.Texto(f, "consentId") ?? string.Empty,
            JsonBson.Texto(f, "resourceId"),
            JsonBson.Texto(f, "familia") ?? string.Empty,
            JsonBson.Texto(f, "fluxo") ?? string.Empty,
            estado,
            coberta?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Data("ultimaExecucaoEm"),
            JsonBson.Texto(f, "ultimoDesfecho"),
            JsonBson.Texto(f, "ultimoCodigoDeErro"),
            f.GetValue("falhasSeguidas", 0).ToInt32(),
            proximo,
            atraso,
            JsonBson.Texto(f, "motivo"),
            JsonBson.Texto(f, "periodicidade"),
            JsonBson.Texto(f, "ultimoCorrelationId"),
            Data("ultimaFalhaEm"));
    }

    /// <summary>O mesmo mapeamento para a lista de fluxos.</summary>
    internal static FluxoConsultado FluxoDe(BsonDocument f, DateTimeOffset agora) => Fluxo(f, agora);
}
