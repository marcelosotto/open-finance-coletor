using System.Collections.Concurrent;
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
/// Um emissor OAuth2 falso para o token do proxy (research R4): <c>client_credentials</c> e <c>refresh_token</c>, com
/// validade curta. Guarda os pedidos pelo tipo de concessão, nunca os segredos.
/// </summary>
internal sealed class EmissorDeTokenFalso : IAsyncDisposable
{
    private readonly ConcurrentQueue<string> _concessoes = new();
    private WebApplication? _app;
    private int _emitidos;

    public Uri Endereco { get; private set; } = new("http://127.0.0.1/token");

    public int ValidadeEmSegundos { get; set; } = 60;

    public IReadOnlyList<string> Concessoes => [.. _concessoes];

    public static async Task<EmissorDeTokenFalso> IniciarAsync()
    {
        var emissor = new EmissorDeTokenFalso();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapPost("/token", async (HttpContext contexto) =>
        {
            var formulario = await contexto.Request.ReadFormAsync();
            var concessao = formulario["grant_type"].ToString();
            emissor._concessoes.Enqueue(concessao);
            if (concessao == "client_credentials" && formulario["client_secret"] != "segredo-local")
            {
                return Results.Json(new JsonObject { ["error"] = "invalid_client" }, statusCode: 401);
            }

            var numero = Interlocked.Increment(ref emissor._emitidos);
            return Results.Json(new JsonObject
            {
                ["access_token"] = $"token-{numero}",
                ["token_type"] = "Bearer",
                ["expires_in"] = emissor.ValidadeEmSegundos,
                ["refresh_token"] = $"refresh-{numero}",
            });
        });
        await app.StartAsync();
        emissor._app = app;
        emissor.Endereco = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/') + "/token");
        return emissor;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
