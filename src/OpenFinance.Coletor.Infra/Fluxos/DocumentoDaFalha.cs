using MongoDB.Bson;
using OpenFinance.Coletor.Dominio.Coleta;

namespace OpenFinance.Coletor.Infra.Fluxos;

/// <summary>A última falha no documento do fluxo (<c>ultimaFalha</c>, RN96), de ida e de volta.</summary>
public static class DocumentoDaFalha
{
    public static BsonDocument Para(UltimaFalha falha)
    {
        ArgumentNullException.ThrowIfNull(falha);
        var documento = new BsonDocument
        {
            ["em"] = new BsonDateTime(falha.Em.UtcDateTime),
            ["desfecho"] = falha.Desfecho,
            ["codigo"] = Valor(falha.Codigo),
            ["chamada"] = BsonNull.Value,
        };
        if (falha.Chamada is { } c)
        {
            documento["chamada"] = new BsonDocument
            {
                ["metodo"] = c.Metodo,
                ["url"] = c.Url,
                ["endpoint"] = Valor(c.Endpoint),
                ["status"] = c.Status is { } status ? status : BsonNull.Value,
                ["timeout"] = c.Timeout,
                ["fapiInteractionId"] = c.FapiInteractionId,
                ["fapiRecebido"] = Valor(c.FapiRecebido),
                ["correlationId"] = c.CorrelationId,
                ["repeticoes"] = c.Repeticoes,
                ["inicioEm"] = new BsonDateTime(c.InicioEm.UtcDateTime),
                ["duracaoMs"] = c.DuracaoMs is { } duracao ? duracao : BsonNull.Value,
                ["errosOficiais"] = new BsonArray(c.ErrosOficiais),
                ["corpo"] = Valor(c.Corpo),
                ["corpoTruncado"] = c.CorpoTruncado,
                ["motivoSemCorpo"] = Valor(c.MotivoSemCorpo),
            };
        }

        return documento;
    }

    /// <summary>A falha gravada, ou nula se o fluxo nunca falhou (ou falhou antes da 0.7.0).</summary>
    public static UltimaFalha? De(BsonDocument fluxo)
    {
        ArgumentNullException.ThrowIfNull(fluxo);
        if (fluxo.GetValue("ultimaFalha", BsonNull.Value) is not BsonDocument d)
        {
            return null;
        }

        ChamadaQueFalhou? chamada = null;
        if (d.GetValue("chamada", BsonNull.Value) is BsonDocument c)
        {
            chamada = new ChamadaQueFalhou(
                Texto(c, "metodo") ?? "GET",
                Texto(c, "url") ?? string.Empty,
                Texto(c, "endpoint"),
                c.GetValue("status", BsonNull.Value) is { IsNumeric: true } status ? status.ToInt32() : null,
                c.GetValue("timeout", false).ToBoolean(),
                Texto(c, "fapiInteractionId") ?? string.Empty,
                Texto(c, "fapiRecebido"),
                Texto(c, "correlationId") ?? string.Empty,
                c.GetValue("repeticoes", 0).ToInt32(),
                Data(c, "inicioEm") ?? Data(d, "em")!.Value,
                c.GetValue("duracaoMs", BsonNull.Value) is { IsNumeric: true } duracao ? duracao.ToInt64() : null,
                c.GetValue("errosOficiais", new BsonArray()).AsBsonArray.Select(e => e.ToString()!).ToList(),
                Texto(c, "corpo"),
                c.GetValue("corpoTruncado", false).ToBoolean(),
                Texto(c, "motivoSemCorpo"));
        }

        return new UltimaFalha(Data(d, "em")!.Value, Texto(d, "desfecho") ?? string.Empty, Texto(d, "codigo"), chamada);
    }

    private static BsonValue Valor(string? texto) => texto is null ? BsonNull.Value : new BsonString(texto);

    private static string? Texto(BsonDocument d, string campo) => d.GetValue(campo, BsonNull.Value) is BsonString s ? s.Value : null;

    private static DateTimeOffset? Data(BsonDocument d, string campo) =>
        d.GetValue(campo, BsonNull.Value) is { IsValidDateTime: true } data ? new DateTimeOffset(data.ToUniversalTime(), TimeSpan.Zero) : null;
}
