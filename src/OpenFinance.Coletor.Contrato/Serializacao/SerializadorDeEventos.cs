using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Contrato.Serializacao;

/// <summary>
/// Serializa os eventos no formato do contrato (research R4): camelCase, data-hora UTC com
/// milissegundos, campo obrigatório vazio como <c>""</c> ou <c>null</c>, campo opcional sem valor fora.
/// </summary>
public static class SerializadorDeEventos
{
    /// <summary>O JSON do evento, em UTF-8 sem BOM.</summary>
    public static byte[] ParaJson(Evento evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        return evento switch
        {
            ChamadaCapturada c => JsonSerializer.SerializeToUtf8Bytes(c, ContextoDoContrato.Default.ChamadaCapturada),
            RespostaCapturada r => JsonSerializer.SerializeToUtf8Bytes(r, ContextoDoContrato.Default.RespostaCapturada),
            PaginacaoConcluida p => JsonSerializer.SerializeToUtf8Bytes(p, ContextoDoContrato.Default.PaginacaoConcluida),
            _ => throw new ArgumentException($"tipo de evento desconhecido: {evento.GetType().Name}.", nameof(evento)),
        };
    }

    /// <summary>Lê um evento pelo <c>eventType</c>.</summary>
    public static Evento DeJson(ReadOnlySpan<byte> json)
    {
        var leitor = new Utf8JsonReader(json);
        using var documento = JsonDocument.ParseValue(ref leitor);
        var raiz = documento.RootElement;
        var tipo = raiz.TryGetProperty("eventType", out var valor) ? valor.GetString() : null;
        Evento? evento = tipo switch
        {
            TiposDeEvento.ChamadaCapturada => raiz.Deserialize(ContextoDoContrato.Default.ChamadaCapturada),
            TiposDeEvento.RespostaCapturada => raiz.Deserialize(ContextoDoContrato.Default.RespostaCapturada),
            TiposDeEvento.PaginacaoConcluida => raiz.Deserialize(ContextoDoContrato.Default.PaginacaoConcluida),
            _ => throw new JsonException($"eventType desconhecido: {tipo}."),
        };
        return evento ?? throw new JsonException("evento nulo.");
    }

    /// <summary>Lê o corpo da resposta do ingestor. Corpo vazio ou inválido devolve nulo.</summary>
    public static RespostaDoIngestor? LerResposta(ReadOnlySpan<byte> json)
    {
        if (json.IsEmpty)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, ContextoDoContrato.Default.RespostaDoIngestor);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>O JSON da resposta do ingestor.</summary>
    public static byte[] ParaJson(RespostaDoIngestor resposta) =>
        JsonSerializer.SerializeToUtf8Bytes(resposta, ContextoDoContrato.Default.RespostaDoIngestor);
}

/// <summary>Data-hora sempre em UTC, com milissegundos: <c>yyyy-MM-ddTHH:mm:ss.fffZ</c>.</summary>
public sealed class ConversorDeInstante : JsonConverter<DateTimeOffset>
{
    public const string Formato = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        DateTimeOffset.Parse(reader.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.UtcDateTime.ToString(Formato, CultureInfo.InvariantCulture));
    }
}

/// <summary>Contexto do gerador de código do System.Text.Json. O código dele é gerado.</summary>
[ExcludeFromCodeCoverage]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    Converters = [typeof(ConversorDeInstante)])]
[JsonSerializable(typeof(ChamadaCapturada))]
[JsonSerializable(typeof(RespostaCapturada))]
[JsonSerializable(typeof(PaginacaoConcluida))]
[JsonSerializable(typeof(RespostaDoIngestor))]
internal sealed partial class ContextoDoContrato : JsonSerializerContext
{
}
