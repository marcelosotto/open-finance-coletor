using System.IO.Compression;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Serializacao;

namespace OpenFinance.Coletor.IngestorFalso;

/// <summary>
/// O ingestor falso do Validador MQD ou do Validador PCM (research R12, contracts/ingestor-falso.md).
/// Valida cada evento contra o JSON Schema e responde pelo contrato de envio.
/// </summary>
public static class IngestorFalsoApp
{
    public static WebApplication Criar(OpcoesDoFalso opcoes)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls($"http://{opcoes.Endereco}:{opcoes.Porta}");
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(opcoes);
        builder.Services.AddSingleton(new EstadoDoFalso(opcoes.GuardarAte));
        builder.Services.AddSingleton(new ValidadorDeEsquema(opcoes.Versao));

        var app = builder.Build();
        app.MapGet("/saude", () => Results.Ok(new { estado = "vivo", opcoes.Destino }));
        app.MapPost("/ingestao/v1/{eventType}", Ingerir);
        app.MapPost("/_falso/roteiro", async (HttpRequest pedido, EstadoDoFalso estado) =>
        {
            var passos = await JsonSerializer.DeserializeAsync<PassoDoRoteiro[]>(pedido.Body, Json).ConfigureAwait(false) ?? [];
            estado.Programar(passos);
            return Results.NoContent();
        });
        app.MapGet("/_falso/recebidos", (EstadoDoFalso estado) => Results.Json(estado.Recebidos(), Json));
        app.MapGet("/_falso/tentativas", (EstadoDoFalso estado) => Results.Json(estado.Tentativas(), Json));
        app.MapGet("/_falso/contagem", (EstadoDoFalso estado) => Results.Json(estado.Contagem(), Json));
        app.MapDelete("/_falso", (EstadoDoFalso estado) =>
        {
            estado.Zerar();
            return Results.NoContent();
        });
        return app;
    }

    /// <summary>Sobe o falso numa porta livre da máquina local e devolve o endereço.</summary>
    public static async Task<IngestorEmExecucao> IniciarAsync(OpcoesDoFalso opcoes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var app = Criar(opcoes with { Porta = 0, Endereco = "127.0.0.1" });
        await app.StartAsync(cancellationToken).ConfigureAwait(false);
        var endereco = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new IngestorEmExecucao(app, new Uri(endereco));
    }

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    private static async Task<IResult> Ingerir(
        string eventType, HttpContext contexto, OpcoesDoFalso opcoes, EstadoDoFalso estado, ValidadorDeEsquema validador)
    {
        var agora = TimeProvider.System.GetUtcNow();
        byte[] corpo;
        try
        {
            corpo = await LerCorpo(contexto.Request).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            estado.Registrar(new TentativaRecebida(agora, eventType, 0, 400));
            return Results.BadRequest();
        }

        var passo = estado.Proximo();
        if (passo is { AtrasoMs: > 0 })
        {
            await Task.Delay(passo.AtrasoMs, contexto.RequestAborted).ConfigureAwait(false);
        }

        if (passo is { Queda: true })
        {
            estado.Registrar(new TentativaRecebida(agora, eventType, 0, 0));
            contexto.Abort();
            return Results.Empty;
        }

        if (opcoes.ExigirCredencial && string.IsNullOrEmpty(contexto.Request.Headers.Authorization))
        {
            estado.Registrar(new TentativaRecebida(agora, eventType, 0, 401));
            return Results.StatusCode(401);
        }

        if (!opcoes.TiposAceitos.Contains(eventType))
        {
            estado.Registrar(new TentativaRecebida(agora, eventType, 0, 404));
            return Results.NotFound();
        }

        JsonElement[] eventos;
        try
        {
            using var documento = JsonDocument.Parse(corpo);
            if (documento.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new JsonException("o corpo não é um array.");
            }

            eventos = [.. documento.RootElement.EnumerateArray().Select(e => e.Clone())];
        }
        catch (JsonException)
        {
            estado.Registrar(new TentativaRecebida(agora, eventType, 0, 400));
            return Results.BadRequest();
        }

        // Um 400 programado sem lista é o lote inteiro inválido: nada é gravado (D19).
        if (passo is not null && (passo.Status is not (202 or 400) || (passo.Status == 400 && passo.Rejected is not { Count: > 0 })))
        {
            estado.Registrar(new TentativaRecebida(agora, eventType, eventos.Length, passo.Status));
            if (passo.RetryAfter is not null)
            {
                contexto.Response.Headers.RetryAfter = passo.RetryAfter;
            }

            return Results.StatusCode(passo.Status);
        }

        var recusas = passo?.Rejected?.ToList() ?? Validar(eventType, eventos, validador);
        var recusadas = recusas.Select(r => r.Index).ToHashSet();
        for (var i = 0; i < eventos.Length; i++)
        {
            if (!recusadas.Contains(i))
            {
                estado.Receber(Recebido(eventos[i], agora));
            }
        }

        var status = passo?.Status ?? 202;
        estado.Registrar(new TentativaRecebida(agora, eventType, eventos.Length, status));
        var resposta = SerializadorDeEventos.ParaJson(new RespostaDoIngestor(recusas.Count == 0 ? null : recusas));
        return Results.Text(System.Text.Encoding.UTF8.GetString(resposta), "application/json", statusCode: status);
    }

    private static List<Recusa> Validar(string eventType, JsonElement[] eventos, ValidadorDeEsquema validador)
    {
        var recusas = new List<Recusa>();
        for (var i = 0; i < eventos.Length; i++)
        {
            var tipo = eventos[i].ValueKind == JsonValueKind.Object && eventos[i].TryGetProperty("eventType", out var t) ? t.GetString() : null;
            var erro = tipo != eventType
                ? $"eventType {tipo} diferente da rota {eventType}"
                : validador.Validar(eventType, eventos[i]);
            if (erro is not null)
            {
                recusas.Add(new Recusa(i, erro));
            }
        }

        return recusas;
    }

    private static EventoRecebido Recebido(JsonElement evento, DateTimeOffset agora)
    {
        string? Texto(string nome) => evento.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        int? Numero(string nome) => evento.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        return new EventoRecebido(Texto("eventId") ?? string.Empty, Texto("eventType") ?? string.Empty, Texto("correlationId"), Numero("page"), agora, evento);
    }

    private static async Task<byte[]> LerCorpo(HttpRequest pedido)
    {
        var gzip = pedido.Headers.ContentEncoding.Any(v => string.Equals(v, "gzip", StringComparison.OrdinalIgnoreCase));
        await using var memoria = new MemoryStream();
        if (gzip)
        {
            await using var descompressor = new GZipStream(pedido.Body, CompressionMode.Decompress);
            await descompressor.CopyToAsync(memoria).ConfigureAwait(false);
        }
        else
        {
            await pedido.Body.CopyToAsync(memoria).ConfigureAwait(false);
        }

        return memoria.ToArray();
    }
}

/// <summary>Um ingestor falso no ar, em processo.</summary>
public sealed class IngestorEmExecucao(WebApplication app, Uri endereco) : IAsyncDisposable
{
    public Uri Endereco { get; } = endereco;

    public EstadoDoFalso Estado => app.Services.GetRequiredService<EstadoDoFalso>();

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync().ConfigureAwait(false);
        await app.DisposeAsync().ConfigureAwait(false);
    }
}
