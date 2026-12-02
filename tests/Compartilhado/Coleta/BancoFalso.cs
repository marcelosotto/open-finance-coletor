using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace OpenFinance.Coletor.Testes.Compartilhado.Coleta;

/// <summary>Uma resposta programada para uma página: status, <c>Retry-After</c>, corpo ou atraso (para o timeout).</summary>
internal sealed record FalhaProgramada(int Status, int? RetryAfter = null, string? Corpo = null, TimeSpan? Atraso = null);

/// <summary>Uma requisição que chegou ao banco falso, como o proxy a recebeu.</summary>
internal sealed record RequisicaoRecebida(string ConsentId, string Caminho, string Consulta, string? Autorizacao, string? Fapi, DateTimeOffset Em);

/// <summary>
/// O proxy do fornecedor e os bancos, em memória, no formato do proxy do Simulator (research R13):
/// <c>/proxy/{consentId}/open-banking/...</c>. Responde transações, faturas, pagamentos, eventos de câmbio e recursos com paginação; o
/// <c>links.next</c> aponta para o endereço do banco (<c>/banco-estavel/open-banking/...</c>), como no Simulator.
/// Falhas programadas por página simulam 429, 423, 529, 5xx, 401, 422 de chave e timeout.
/// </summary>
internal sealed class BancoFalso : IAsyncDisposable
{
    private readonly ConcurrentQueue<RequisicaoRecebida> _recebidas = new();
    private readonly ConcurrentDictionary<int, ConcurrentQueue<FalhaProgramada>> _falhas = new();
    private WebApplication? _app;

    public Uri Proxy { get; private set; } = new("http://127.0.0.1/proxy");

    /// <summary>Quantos registros cada consulta paginada tem.</summary>
    public int Registros { get; set; } = 2500;

    /// <summary>O máximo por página que o banco aplica (RN40).</summary>
    public int MaximoPorPagina { get; set; } = 1000;

    /// <summary>O token que o proxy aceita. Nulo: qualquer <c>Bearer</c>.</summary>
    public string? TokenAceito { get; set; }

    /// <summary>Os recursos que a API de Recursos devolve.</summary>
    public List<(string Tipo, string ResourceId, string Status)> Recursos { get; } = [];

    /// <summary>O <c>data.status</c> do <c>GET /consents/{consentId}</c> (RN55). Nulo: o banco responde 500.</summary>
    public string? EstadoDoConsentimento { get; set; } = "AUTHORISED";

    /// <summary>Sem <c>meta.totalRecords</c>, como um contrato que não o declara.</summary>
    public bool SemTotalDeclarado { get; set; }

    public IReadOnlyList<RequisicaoRecebida> Recebidas => [.. _recebidas];

    public static async Task<BancoFalso> IniciarAsync()
    {
        var banco = new BancoFalso();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapGet("/proxy/{consentId}/{**rota}", (string consentId, string rota, HttpContext contexto) => banco.ResponderAsync(consentId, rota, contexto));
        await app.StartAsync();
        banco._app = app;
        banco.Proxy = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/') + "/proxy");
        return banco;
    }

    /// <summary>Programa as próximas respostas da página, em ordem. Depois delas, a página responde normalmente.</summary>
    public void Falhar(int pagina, params FalhaProgramada[] falhas)
    {
        var fila = _falhas.GetOrAdd(pagina, _ => new ConcurrentQueue<FalhaProgramada>());
        foreach (var falha in falhas)
        {
            fila.Enqueue(falha);
        }
    }

    public void Limpar()
    {
        _recebidas.Clear();
        _falhas.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private async Task<IResult> ResponderAsync(string consentId, string rota, HttpContext contexto)
    {
        var autorizacao = contexto.Request.Headers.Authorization.ToString();
        var consulta = contexto.Request.Query;
        _recebidas.Enqueue(new RequisicaoRecebida(
            Uri.UnescapeDataString(consentId), "/" + rota, contexto.Request.QueryString.Value ?? string.Empty, autorizacao,
            contexto.Request.Headers["x-fapi-interaction-id"].ToString(), DateTimeOffset.UtcNow));
        if (!autorizacao.StartsWith("Bearer ", StringComparison.Ordinal) || (TokenAceito is not null && autorizacao != "Bearer " + TokenAceito))
        {
            return Results.Problem(title: "Token do proxy recusado", statusCode: 401);
        }

        if (rota.Contains("/consents/", StringComparison.Ordinal))
        {
            return EstadoDoConsentimento is { } estado
                ? Results.Text($$$"""{"data":{"consentId":"{{{Uri.UnescapeDataString(consentId)}}}","status":"{{{estado}}}"},"links":{"self":"x"},"meta":{}}""", "application/json")
                : Results.Text("""{"errors":[{"code":"ERRO_500","title":"Falha","detail":"Falha"}]}""", "application/json", statusCode: 500);
        }

        var pagina = int.TryParse(consulta["page"], CultureInfo.InvariantCulture, out var p) ? p : 1;
        if (_falhas.TryGetValue(pagina, out var fila) && fila.TryDequeue(out var falha))
        {
            if (falha.Atraso is { } atraso)
            {
                await Task.Delay(atraso, contexto.RequestAborted);
            }

            if (falha.RetryAfter is { } segundos)
            {
                contexto.Response.Headers.RetryAfter = segundos.ToString(CultureInfo.InvariantCulture);
            }

            return Results.Text(falha.Corpo ?? $$"""{"errors":[{"code":"ERRO_{{falha.Status}}","title":"Falha programada","detail":"Falha programada"}]}""", "application/json", statusCode: falha.Status);
        }

        contexto.Response.Headers["x-fapi-interaction-id"] = contexto.Request.Headers["x-fapi-interaction-id"].ToString();
        if (rota.EndsWith("/payments", StringComparison.Ordinal))
        {
            return Results.Text("""{"data":{"contractId":"contrato-1","paidInstalments":3},"links":{"self":"x"},"meta":{}}""", "application/json");
        }

        var tamanho = Math.Min(MaximoPorPagina, int.TryParse(consulta["page-size"], CultureInfo.InvariantCulture, out var t) ? t : 25);
        var recursos = rota.EndsWith("/resources", StringComparison.Ordinal);
        var total = recursos ? Recursos.Count : Registros;
        var campo = rota.EndsWith("/bills", StringComparison.Ordinal) ? "billId"
            : rota.EndsWith("/events", StringComparison.Ordinal) ? "eventSequenceNumber"
            : recursos ? "resourceId" : "transactionId";
        var dados = new JsonArray();
        for (var i = (pagina - 1) * tamanho; i < Math.Min(total, pagina * tamanho); i++)
        {
            dados.Add(recursos
                ? new JsonObject { ["type"] = Recursos[i].Tipo, ["resourceId"] = Recursos[i].ResourceId, ["status"] = Recursos[i].Status }
                : new JsonObject { [campo] = $"{campo}-{i}", ["amount"] = new JsonObject { ["amount"] = "10.00", ["currency"] = "BRL" } });
        }

        var totalDePaginas = Math.Max(1, (total + tamanho - 1) / tamanho);
        var meta = new JsonObject { ["totalPages"] = totalDePaginas };
        if (!SemTotalDeclarado)
        {
            meta["totalRecords"] = total;
        }

        var resposta = new JsonObject { ["data"] = dados, ["meta"] = meta, ["links"] = new JsonObject { ["self"] = $"/banco-estavel/{rota}" } };
        if (pagina < totalDePaginas)
        {
            var chave = $"k{pagina}";
            resposta["links"]!["next"] = $"/banco-estavel/{rota}?page={pagina + 1}&page-size={tamanho}&pagination-key={chave}";
        }

        return Results.Text(resposta.ToJsonString(), "application/json");
    }
}
