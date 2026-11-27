using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Operacao;

/// <summary>O Host só no papel <c>operacao</c>, com um banco próprio por teste e o token local (spec 008).</summary>
internal sealed class AmbienteDaApi : IAsyncDisposable
{
    public const string Token = "token-de-servico-de-teste";
    public const string Canal = "plataforma-de-alertas:plantao";
    public static readonly string BancoEstavel = "11111111-1111-4111-8111-111111111111";
    public static readonly string BancoLento = "22222222-2222-4222-8222-222222222222";

    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly string _nome = $"api-{Guid.NewGuid():N}";
    private readonly ContainersFixture _containers;

    public AmbienteDaApi(ContainersFixture containers, IReadOnlyDictionary<string, string?>? configuracao = null)
    {
        _containers = containers;
        var valores = new Dictionary<string, string?>
        {
            ["Coletor:Papeis:0"] = "operacao",
            ["Coletor:Mongo:Conexao"] = containers.ConexaoDoMongo,
            ["Coletor:Mongo:Banco"] = _nome,
            ["Coletor:Redis:Conexao"] = containers.ConexaoDoRedis,
            ["Coletor:Operacao:Token"] = Token,
            ["Coletor:Operacao:CanaisDeAlerta:0"] = Canal,
            ["Coletor:Operacao:Releitura"] = "00:00:00.200",
        };
        foreach (var (chave, valor) in configuracao ?? new Dictionary<string, string?>())
        {
            valores[chave] = valor;
        }

        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Testes");
            foreach (var (chave, valor) in valores)
            {
                web.UseSetting(chave, valor);
            }

            web.ConfigureLogging(l => l.AddProvider(Logs).SetMinimumLevel(LogLevel.Trace));
        });
        Cliente = _fabrica.CreateClient();
        Cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        Cliente.DefaultRequestHeaders.Add("X-Usuario", "helena");
        Cliente.DefaultRequestHeaders.Add("X-Perfil", "engenharia");
    }

    public HttpClient Cliente { get; }

    public RegistroDeLogs Logs { get; } = new();

    public IServiceProvider Servicos => _fabrica.Services;

    public IMongoDatabase Banco => new MongoClient(_containers.ConexaoDoMongo).GetDatabase(_nome);

    public HttpClient SemToken() => _fabrica.CreateClient();

    public static HttpRequestMessage Pedido(HttpMethod metodo, string rota, string? corpo = null, string? motivo = "mudança de teste aprovada", string? ifMatch = null, string tipo = "application/json")
    {
        var pedido = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        if (corpo is not null)
        {
            pedido.Content = new StringContent(corpo, Encoding.UTF8, tipo);
        }

        if (motivo is not null)
        {
            pedido.Headers.Add("X-Motivo", motivo);
        }

        if (ifMatch is not null)
        {
            pedido.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return pedido;
    }

    public async Task<(int Status, JsonNode? Corpo, HttpResponseMessage Resposta)> EnviarAsync(HttpRequestMessage pedido)
    {
        var resposta = await Cliente.SendAsync(pedido, TestContext.Current.CancellationToken);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return ((int)resposta.StatusCode, texto.Length == 0 ? null : JsonNode.Parse(texto), resposta);
    }

    public Task<(int Status, JsonNode? Corpo, HttpResponseMessage Resposta)> GetAsync(string rota) => EnviarAsync(Pedido(HttpMethod.Get, rota, motivo: null));

    /// <summary>Um consentimento na base da spec 004, com o pseudônimo e as contas.</summary>
    public Task ConsentimentoAsync(string consentId, string org, string documentHash, string versao, string estado = "AUTHORISED", string? accountHash = null, BsonDocument? rejection = null) =>
        Banco.GetCollection<BsonDocument>("consentimentos").InsertOneAsync(
            new BsonDocument
            {
                ["_id"] = consentId,
                ["serverOrgId"] = org,
                ["endpointUriPrefix"] = "http://banco.local",
                ["estado"] = estado,
                ["permissoes"] = new BsonArray { "ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ" },
                ["atualizadoEm"] = new BsonDateTime(DateTime.UtcNow),
                ["rejection"] = (BsonValue?)rejection ?? BsonNull.Value,
                ["documentHash"] = documentHash,
                ["versaoDaChave"] = versao,
                ["contas"] = accountHash is null ? new BsonArray() : new BsonArray { new BsonDocument { ["accountId"] = "conta-1", ["accountHash"] = accountHash } },
                ["recursos"] = new BsonArray { new BsonDocument { ["tipo"] = "ACCOUNT", ["resourceId"] = "conta-1", ["status"] = "AVAILABLE" } },
            },
            cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>Um fluxo da spec 004 no estado pedido.</summary>
    public Task FluxoAsync(string id, string org, string consentId, string estado, DateTime? vencimento = null, string familia = "contas", BsonDocument? extras = null) =>
        Banco.GetCollection<BsonDocument>("fluxos").InsertOneAsync(
            new BsonDocument
            {
                ["_id"] = id,
                ["transmissora"] = org,
                ["consentId"] = consentId,
                ["familia"] = familia,
                ["resourceId"] = "conta-1",
                ["fluxo"] = "transacoes",
                ["estado"] = estado,
                ["periodicidade"] = "P1D",
                ["proximoVencimento"] = new BsonDateTime(vencimento ?? DateTime.UtcNow.AddHours(1)),
                ["falhasSeguidas"] = estado == "em_quarentena" ? 5 : 0,
                ["leaseDono"] = BsonNull.Value,
                ["leaseAte"] = BsonNull.Value,
                ["dataCoberta"] = new BsonDateTime(new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc)),
            }.Merge(extras ?? new BsonDocument(), overwriteExistingElements: true),
            cancellationToken: TestContext.Current.CancellationToken);

    public static string Hash(char c) => new(c, 64);

    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await _fabrica.DisposeAsync();
        await new MongoClient(_containers.ConexaoDoMongo).DropDatabaseAsync(_nome);
    }
}
