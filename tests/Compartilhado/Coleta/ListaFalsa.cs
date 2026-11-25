using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace OpenFinance.Coletor.Testes.Compartilhado.Coleta;

/// <summary>
/// A lista de consentimentos do contrato, em memória (research R13): paginação por <c>consentId</c>,
/// <c>links.next</c> relativo, filtro <c>atualizadoDesde</c>, 400 para <c>tamanho</c> fora da faixa e falha
/// provocada numa página. Guarda os pedidos recebidos.
/// </summary>
internal sealed class ListaFalsa : IAsyncDisposable
{
    public const string Caminho = "/admin/proxy/consentimentos";

    private readonly ConcurrentDictionary<string, JsonObject> _consentimentos = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _pedidos = new();
    private WebApplication? _app;

    /// <summary>A página que responde 503, uma vez. Nula: nenhuma falha.</summary>
    public int? FalharNaPagina { get; set; }

    public Uri Endereco { get; private set; } = new("http://127.0.0.1/");

    public IReadOnlyCollection<string> Pedidos => [.. _pedidos];

    public static async Task<ListaFalsa> IniciarAsync()
    {
        var lista = new ListaFalsa();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapGet(Caminho, (HttpContext contexto) => lista.Responder(contexto));
        await app.StartAsync();
        var endereco = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        lista._app = app;
        lista.Endereco = new Uri(endereco.TrimEnd('/') + Caminho);
        return lista;
    }

    public void Por(JsonObject consentimento) => _consentimentos[Consentimentos.ConsentId(consentimento)] = (JsonObject)consentimento.DeepClone();

    public void Tirar(string consentId) => _consentimentos.TryRemove(consentId, out _);

    public void Limpar()
    {
        _consentimentos.Clear();
        _pedidos.Clear();
        FalharNaPagina = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private IResult Responder(HttpContext contexto)
    {
        var consulta = contexto.Request.Query;
        _pedidos.Enqueue(contexto.Request.QueryString.Value ?? string.Empty);
        var pagina = int.TryParse(consulta["pagina"], CultureInfo.InvariantCulture, out var p) ? p : 1;
        var tamanho = int.TryParse(consulta["tamanho"], CultureInfo.InvariantCulture, out var t) ? t : 500;
        if (tamanho is < 1 or > 1000)
        {
            return Results.Problem(title: "tamanho fora da faixa", statusCode: 400);
        }

        DateTimeOffset? desde = null;
        if (consulta.TryGetValue("atualizadoDesde", out var texto))
        {
            if (!DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var valor))
            {
                return Results.Problem(title: "atualizadoDesde inválido", statusCode: 400);
            }

            desde = valor;
        }

        if (FalharNaPagina == pagina)
        {
            FalharNaPagina = null;
            return Results.StatusCode(503);
        }

        var filtrados = _consentimentos.Values
            .Where(c => desde is null || DateTimeOffset.Parse(c["atualizadoEm"]!.GetValue<string>(), CultureInfo.InvariantCulture) >= desde)
            .OrderBy(Consentimentos.ConsentId, StringComparer.Ordinal)
            .ToList();
        var totalDePaginas = Math.Max(1, (filtrados.Count + tamanho - 1) / tamanho);
        var dados = new JsonArray([.. filtrados.Skip((pagina - 1) * tamanho).Take(tamanho).Select(c => (JsonNode)c.DeepClone())]);
        var resposta = new JsonObject
        {
            ["data"] = dados,
            ["meta"] = new JsonObject { ["totalRecords"] = filtrados.Count, ["totalPages"] = totalDePaginas },
        };
        if (pagina < totalDePaginas)
        {
            var proxima = $"{Caminho}?pagina={pagina + 1}&tamanho={tamanho}";
            if (desde is not null)
            {
                proxima += "&atualizadoDesde=" + Uri.EscapeDataString(texto.ToString());
            }

            resposta["links"] = new JsonObject { ["next"] = proxima };
        }

        return Results.Text(resposta.ToJsonString(), "application/json");
    }
}
