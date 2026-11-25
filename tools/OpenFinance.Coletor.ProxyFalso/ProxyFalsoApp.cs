using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace OpenFinance.Coletor.ProxyFalso;

/// <summary>Opções da linha de comando (contracts/proxy-falso.md).</summary>
public sealed record OpcoesDoProxyFalso
{
    public string Prefixo { get; init; } = "/proxy";

    public int Porta { get; init; } = 8080;

    public string Endereco { get; init; } = "0.0.0.0";

    public static OpcoesDoProxyFalso Ler(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var opcoes = new OpcoesDoProxyFalso();
        for (var i = 0; i < args.Length; i++)
        {
            string Valor() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"falta o valor de {args[i]}.");
            opcoes = args[i] switch
            {
                "--prefixo" => opcoes with { Prefixo = Valor() },
                "--porta" => opcoes with { Porta = int.Parse(Valor(), System.Globalization.CultureInfo.InvariantCulture) },
                "--endereco" => opcoes with { Endereco = Valor() },
                _ => throw new ArgumentException($"opção desconhecida: {args[i]}."),
            };
        }

        return opcoes;
    }
}

/// <summary>Uma resposta programada em <c>/_falso/roteiro</c>.</summary>
public sealed record PassoDoProxy
{
    public int Status { get; init; } = 200;

    public Dictionary<string, string>? Cabecalhos { get; init; }

    public string? Corpo { get; init; }

    public string? CorpoBase64 { get; init; }

    public int AtrasoMs { get; init; }

    /// <summary>Em quantos pedaços o corpo vai.</summary>
    public int Blocos { get; init; } = 1;

    public int IntervaloEntreBlocosMs { get; init; }

    /// <summary>Manda os cabeçalhos e para de mandar o corpo depois do primeiro bloco.</summary>
    public bool TravarNoCorpo { get; init; }

    public bool Queda { get; init; }

    public int Vezes { get; init; } = 1;
}

/// <summary>Uma requisição recebida.</summary>
public sealed record RequisicaoRecebida(
    string Metodo, string ConsentId, string Rota, string Query, Dictionary<string, string> Cabecalhos, string Corpo, DateTimeOffset Em);

/// <summary>Roteiro e recebidos em memória.</summary>
public sealed class EstadoDoProxy
{
    private readonly Lock _trava = new();
    private readonly LinkedList<PassoDoProxy> _roteiro = new();
    private readonly List<RequisicaoRecebida> _recebidos = [];

    public void Programar(IEnumerable<PassoDoProxy> passos)
    {
        ArgumentNullException.ThrowIfNull(passos);
        lock (_trava)
        {
            foreach (var passo in passos)
            {
                _roteiro.AddLast(passo);
            }
        }
    }

    public PassoDoProxy? Proximo()
    {
        lock (_trava)
        {
            if (_roteiro.First is not { } primeiro)
            {
                return null;
            }

            var passo = primeiro.Value;
            if (passo.Vezes <= 1)
            {
                _roteiro.RemoveFirst();
            }
            else
            {
                primeiro.Value = passo with { Vezes = passo.Vezes - 1 };
            }

            return passo;
        }
    }

    public void Receber(RequisicaoRecebida requisicao)
    {
        lock (_trava)
        {
            _recebidos.Add(requisicao);
        }
    }

    public IReadOnlyList<RequisicaoRecebida> Recebidos()
    {
        lock (_trava)
        {
            return [.. _recebidos];
        }
    }

    public void Zerar()
    {
        lock (_trava)
        {
            _roteiro.Clear();
            _recebidos.Clear();
        }
    }
}

/// <summary>O proxy falso do fornecedor de Open Finance (research R11).</summary>
public static class ProxyFalsoApp
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    public static WebApplication Criar(OpcoesDoProxyFalso opcoes)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls($"http://{opcoes.Endereco}:{opcoes.Porta}");
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(opcoes);
        builder.Services.AddSingleton<EstadoDoProxy>();
        var app = builder.Build();
        var prefixo = opcoes.Prefixo.TrimEnd('/');
        app.MapGet("/saude", () => Results.Ok(new { estado = "vivo" }));
        app.MapPost("/_falso/roteiro", async (HttpRequest pedido, EstadoDoProxy estado) =>
        {
            estado.Programar(await JsonSerializer.DeserializeAsync<PassoDoProxy[]>(pedido.Body, Json).ConfigureAwait(false) ?? []);
            return Results.NoContent();
        });
        app.MapGet("/_falso/recebidos", (EstadoDoProxy estado) => Results.Json(estado.Recebidos(), Json));
        app.MapDelete("/_falso", (EstadoDoProxy estado) =>
        {
            estado.Zerar();
            return Results.NoContent();
        });
        app.Map(prefixo + "/{consentId}/{**rota}", Atender);
        return app;
    }

    /// <summary>Sobe numa porta livre da máquina local.</summary>
    public static async Task<ProxyEmExecucao> IniciarAsync(OpcoesDoProxyFalso opcoes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var app = Criar(opcoes with { Porta = 0, Endereco = "127.0.0.1" });
        await app.StartAsync(cancellationToken).ConfigureAwait(false);
        var endereco = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new ProxyEmExecucao(app, new Uri(endereco.TrimEnd('/') + opcoes.Prefixo.TrimEnd('/')));
    }

    private static async Task Atender(HttpContext contexto, string consentId, string? rota, EstadoDoProxy estado)
    {
        using var leitor = new StreamReader(contexto.Request.Body, Encoding.UTF8);
        var corpoRecebido = await leitor.ReadToEndAsync(contexto.RequestAborted).ConfigureAwait(false);
        estado.Receber(new RequisicaoRecebida(
            contexto.Request.Method,
            consentId,
            "/" + (rota ?? string.Empty),
            contexto.Request.QueryString.Value ?? string.Empty,
            contexto.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase),
            corpoRecebido,
            DateTimeOffset.UtcNow));

        var passo = estado.Proximo() ?? new PassoDoProxy
        {
            Cabecalhos = new() { ["Content-Type"] = "application/json", ["x-fapi-interaction-id"] = contexto.Request.Headers["x-fapi-interaction-id"].ToString() },
            Corpo = JsonSerializer.Serialize(new { data = new { consentId, rota = "/" + rota }, links = new { self = "https://srv.exemplo/x" }, meta = new { totalRecords = 1 } }),
        };
        if (passo.AtrasoMs > 0)
        {
            await Task.Delay(passo.AtrasoMs, contexto.RequestAborted).ConfigureAwait(false);
        }

        if (passo.Queda)
        {
            contexto.Abort();
            return;
        }

        contexto.Response.StatusCode = passo.Status;
        foreach (var (nome, valor) in passo.Cabecalhos ?? [])
        {
            if (string.Equals(nome, "Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                contexto.Response.ContentType = valor;
            }
            else if (!string.IsNullOrEmpty(valor))
            {
                contexto.Response.Headers[nome] = valor;
            }
        }

        var corpo = passo.CorpoBase64 is { } base64 ? Convert.FromBase64String(base64) : Encoding.UTF8.GetBytes(passo.Corpo ?? string.Empty);
        var blocos = Math.Max(1, passo.Blocos);
        var tamanho = (int)Math.Ceiling(corpo.Length / (double)blocos);
        for (var i = 0; i < blocos; i++)
        {
            var inicio = i * tamanho;
            if (inicio >= corpo.Length)
            {
                break;
            }

            await contexto.Response.Body.WriteAsync(corpo.AsMemory(inicio, Math.Min(tamanho, corpo.Length - inicio)), contexto.RequestAborted).ConfigureAwait(false);
            await contexto.Response.Body.FlushAsync(contexto.RequestAborted).ConfigureAwait(false);
            if (passo.TravarNoCorpo)
            {
                await Task.Delay(Timeout.Infinite, contexto.RequestAborted).ConfigureAwait(false);
            }

            if (passo.IntervaloEntreBlocosMs > 0 && i < blocos - 1)
            {
                await Task.Delay(passo.IntervaloEntreBlocosMs, contexto.RequestAborted).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>Um proxy falso no ar, em processo. <see cref="Endereco"/> já inclui o prefixo.</summary>
public sealed class ProxyEmExecucao(WebApplication app, Uri endereco) : IAsyncDisposable
{
    public Uri Endereco { get; } = endereco;

    public EstadoDoProxy Estado => app.Services.GetRequiredService<EstadoDoProxy>();

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync().ConfigureAwait(false);
        await app.DisposeAsync().ConfigureAwait(false);
    }
}
