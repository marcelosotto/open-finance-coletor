using System.Globalization;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>Conversão entre o JSON da API e o BSON das coleções.</summary>
internal static class JsonBson
{
    private static readonly JsonWriterSettings Relaxado = new() { OutputMode = JsonOutputMode.RelaxedExtendedJson };

    public static BsonDocument Documento(string json) => BsonDocument.Parse(json);

    public static string Json(BsonValue valor) => valor is { IsBsonDocument: true } ? valor.AsBsonDocument.ToJson(Relaxado) : "null";

    public static BsonValue Texto(string? texto) => texto is null ? BsonNull.Value : new BsonString(texto);

    public static string? Texto(BsonDocument documento, string campo) =>
        documento.GetValue(campo, BsonNull.Value) is { IsString: true } valor ? valor.AsString : null;

    public static DateTimeOffset Data(BsonValue valor) => new(valor.ToUniversalTime(), TimeSpan.Zero);

    public static string ChaveDeData(DateTimeOffset em, string id) => string.Create(CultureInfo.InvariantCulture, $"{em.ToUnixTimeMilliseconds()}|{id}");

    /// <summary>Lê a chave <c>{ms}|{id}</c> do cursor das listas por data; <see cref="CursorInvalidoException"/> se não serve.</summary>
    public static (DateTime Em, ObjectId Id) LerChaveDeData(string chave)
    {
        var partes = chave.Split('|');
        return partes.Length == 2
            && long.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ms)
            && ObjectId.TryParse(partes[1], out var id)
            ? (DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime, id)
            : throw new CursorInvalidoException();
    }

    /// <summary>O filtro "depois de" numa lista da mais nova para a mais antiga, por <c>em</c> e <c>_id</c>.</summary>
    public static FilterDefinition<BsonDocument> AntesDe(string? depoisDe)
    {
        if (depoisDe is null)
        {
            return Builders<BsonDocument>.Filter.Empty;
        }

        var (em, id) = LerChaveDeData(depoisDe);
        var f = Builders<BsonDocument>.Filter;
        return f.Lt("em", em) | (f.Eq("em", em) & f.Lt("_id", id));
    }
}

/// <summary>As seções da spec 008 na coleção <c>configuracao</c>, com o histórico em <c>historico</c> (research R1).</summary>
public sealed class RepositorioDeSecoesMongo(IMongoDatabase banco) : IRepositorioDeSecoes, IHistoricoDaConfiguracao
{
    private readonly IMongoCollection<BsonDocument> _configuracao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .WithWriteConcern(WriteConcern.WMajority)
        .WithReadConcern(ReadConcern.Majority)
        .GetCollection<BsonDocument>(ColecoesDaColeta.Configuracao);

    private readonly IMongoCollection<BsonDocument> _historico = banco.WithWriteConcern(WriteConcern.WMajority).GetCollection<BsonDocument>(ColecoesDaColeta.Historico);

    private static FilterDefinitionBuilder<BsonDocument> Filtro => Builders<BsonDocument>.Filter;

    public async Task<SecaoGravada?> LerAsync(string secao, CancellationToken cancellationToken)
    {
        var documento = await _configuracao.Find(Filtro.Eq("_id", secao)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null
            ? null
            : new SecaoGravada(secao, documento["versao"].ToInt64(), JsonBson.Json(documento["valor"]), JsonBson.Data(documento["atualizadoEm"]));
    }

    public async Task<bool> SemearAsync(string secao, string valorJson, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var valor = JsonBson.Documento(valorJson);
        try
        {
            await _configuracao.InsertOneAsync(
                new BsonDocument { ["_id"] = secao, ["versao"] = 1L, ["valor"] = valor, ["atualizadoEm"] = new BsonDateTime(agora.UtcDateTime) },
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }

        await _historico.InsertOneAsync(
            Registro(secao, secao, 1, "semente", new Autoria("sistema", null, "valor inicial da configuração do serviço", null, null, "semente"), BsonNull.Value, valor, agora),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> GravarAsync(string secao, long versaoLida, string valorJson, Autoria autoria, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(autoria);
        var valor = JsonBson.Documento(valorJson);
        var nova = versaoLida + 1;
        var antes = await _configuracao.FindOneAndUpdateAsync(
            Filtro.Eq("_id", secao) & Filtro.Eq("versao", versaoLida),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("versao", nova),
                Builders<BsonDocument>.Update.Set("valor", valor),
                Builders<BsonDocument>.Update.Set("atualizadoEm", new BsonDateTime(agora.UtcDateTime))),
            new FindOneAndUpdateOptions<BsonDocument> { ReturnDocument = ReturnDocument.Before },
            cancellationToken).ConfigureAwait(false);
        if (antes is null)
        {
            return false;
        }

        try
        {
            await _historico.InsertOneAsync(Registro(secao, secao, nova, "alterar", autoria, antes["valor"], valor, agora), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            // Sem histórico, a mudança não vale: volta a versão anterior, se ninguém mudou depois (RN84).
            await _configuracao.UpdateOneAsync(
                Filtro.Eq("_id", secao) & Filtro.Eq("versao", nova),
                Builders<BsonDocument>.Update.Combine(
                    Builders<BsonDocument>.Update.Set("versao", versaoLida),
                    Builders<BsonDocument>.Update.Set("valor", antes["valor"]),
                    Builders<BsonDocument>.Update.Set("atualizadoEm", antes["atualizadoEm"])),
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        return true;
    }

    public async Task<Pagina<RegistroDoHistorico>> ListarAsync(string? secao, int limite, string? depoisDe, CancellationToken cancellationToken)
    {
        var filtro = JsonBson.AntesDe(depoisDe);
        if (secao is not null)
        {
            filtro &= Filtro.Eq("secao", secao);
        }

        var documentos = await _historico.Find(filtro)
            .Sort(Builders<BsonDocument>.Sort.Descending("em").Descending("_id"))
            .Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var itens = documentos.Take(limite).Select(d => new RegistroDoHistorico(
            d["_id"].ToString()!,
            d["secao"].AsString,
            JsonBson.Texto(d, "chave") ?? d["secao"].AsString,
            d["versao"].ToInt64(),
            JsonBson.Texto(d, "acao") ?? "alterar",
            d["usuario"].AsString,
            JsonBson.Texto(d, "perfil"),
            d["motivo"].AsString,
            JsonBson.Texto(d, "aprovador"),
            JsonBson.Texto(d, "propostaId"),
            JsonBson.Texto(d, "correlationId"),
            d.GetValue("antes", BsonNull.Value).IsBsonDocument ? JsonBson.Json(d["antes"]) : null,
            JsonBson.Json(d.GetValue("depois", BsonNull.Value)),
            JsonBson.Data(d["em"]))).ToList();
        var proxima = documentos.Count > limite ? JsonBson.ChaveDeData(itens[^1].Em, itens[^1].Id) : null;
        return new Pagina<RegistroDoHistorico>(itens, proxima);
    }

    /// <summary>Um registro do histórico (RN84), com os cabeçalhos da RN86.</summary>
    internal static BsonDocument Registro(string secao, string chave, long versao, string acao, Autoria autoria, BsonValue antes, BsonValue depois, DateTimeOffset agora) => new()
    {
        ["secao"] = secao,
        ["chave"] = chave,
        ["versao"] = versao,
        ["acao"] = acao,
        ["usuario"] = autoria.Usuario,
        ["perfil"] = JsonBson.Texto(autoria.Perfil),
        ["motivo"] = autoria.Motivo,
        ["aprovador"] = JsonBson.Texto(autoria.Aprovador),
        ["propostaId"] = JsonBson.Texto(autoria.PropostaId),
        ["antes"] = antes,
        ["depois"] = depois,
        ["em"] = new BsonDateTime(agora.UtcDateTime),
        ["correlationId"] = autoria.CorrelationId,
    };
}
