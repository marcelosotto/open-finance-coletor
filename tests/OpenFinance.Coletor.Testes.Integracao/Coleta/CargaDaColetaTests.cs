using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>
/// As metas de volume (T059, SC-004, SC-007). Levam minutos, então só rodam com <c>COLETOR_CARGA=1</c>, no quickstart
/// e antes de cada release; no CI aparecem como ignoradas, com o motivo.
/// </summary>
[Trait("Category", "carga")]
public sealed class CargaDaColetaTests(ContainersFixture containers)
{
    private const int Total = 600_000;

    private static void SoComCarga() =>
        Assert.SkipUnless(Environment.GetEnvironmentVariable("COLETOR_CARGA") == "1", "Teste de carga: rode com COLETOR_CARGA=1 (quickstart, passo 9).");

    [Fact(Timeout = 3_600_000)]
    public async Task A_lista_inteira_de_600_mil_em_ate_30_minutos_e_10_mil_mudancas_em_ate_1_minuto()
    {
        SoComCarga();
        var ct = TestContext.Current.CancellationToken;
        await using var lista = await ListaGerada.IniciarAsync(Total);
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo, lista.Endereco);
        ambiente.Opcoes.Lista.Tamanho = 1000;
        await Indices.CriarAsync(ambiente.Banco, ct);
        using var cliente = new HttpClient();

        var inteira = Stopwatch.StartNew();
        Assert.Equal(TipoDeConferencia.Inteira, (await ambiente.Conferencia(cliente).RodarSeDevidaAsync(ct))!.Tipo);
        inteira.Stop();
        Assert.Equal(Total, await ambiente.Colecao(ColecoesDaColeta.Consentimentos).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: ct));
        Assert.True(inteira.Elapsed <= TimeSpan.FromMinutes(30), $"a lista inteira levou {inteira.Elapsed} (SC-004).");

        lista.Mudar(10_000, ambiente.Relogio.GetUtcNow());
        ambiente.Relogio.Advance(TimeSpan.FromHours(1));
        var mudancas = Stopwatch.StartNew();
        Assert.Equal(TipoDeConferencia.Mudancas, (await ambiente.Conferencia(cliente).RodarSeDevidaAsync(ct))!.Tipo);
        mudancas.Stop();
        Assert.True(mudancas.Elapsed <= TimeSpan.FromMinutes(1), $"as 10 mil mudanças levaram {mudancas.Elapsed} (SC-004).");
        TestContext.Current.SendDiagnosticMessage($"Lista inteira: {inteira.Elapsed}. Mudanças: {mudancas.Elapsed}.");
    }

    [Fact(Timeout = 3_600_000)]
    public async Task Ligar_um_fluxo_com_600_mil_consentimentos_em_ate_10_minutos()
    {
        SoComCarga();
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        await Indices.CriarAsync(ambiente.Banco, ct);
        var modelo = LeituraDoConsentimento.LerObjeto(Fixtures.Json(Fixtures.Mariana()), Fixtures.Pseudonimizacao()).Consentimento!;
        var colecao = ambiente.Colecao(ColecoesDaColeta.Consentimentos);
        for (var lote = 0; lote < Total; lote += 10_000)
        {
            await colecao.InsertManyAsync(Enumerable.Range(lote, 10_000).Select(i => Documento(modelo, i)), cancellationToken: ct);
        }

        ambiente.Configuracao.Atual = new ConfiguracaoDeFluxos { Ligados = [] };
        await ambiente.Reconciliador().ReconciliarAsync(ct);
        ambiente.Configuracao.Atual = ConfiguracaoDeFluxos.Padrao();

        var ligar = Stopwatch.StartNew();
        await ambiente.Reconciliador().ReconciliarAsync(ct);
        ligar.Stop();

        Assert.Equal(Total, await ambiente.Colecao(ColecoesDaColeta.Fluxos).CountDocumentsAsync(Builders<BsonDocument>.Filter.Eq("fluxo", "transacoes"), cancellationToken: ct));
        Assert.True(ligar.Elapsed <= TimeSpan.FromMinutes(10), $"ligar o fluxo levou {ligar.Elapsed} (SC-007).");
        TestContext.Current.SendDiagnosticMessage($"Ligar o fluxo: {ligar.Elapsed}.");
    }

    private static BsonDocument Documento(Consentimento modelo, int i) => new()
    {
        ["_id"] = $"urn:carga:{i:D7}",
        ["serverOrgId"] = modelo.ServerOrgId.ToString("D"),
        ["endpointUriPrefix"] = modelo.EndpointUriPrefix,
        ["estado"] = modelo.Estado,
        ["permissoes"] = new BsonArray(modelo.Permissoes),
        ["expiraEm"] = BsonNull.Value,
        ["atualizadoEm"] = new BsonDateTime(modelo.AtualizadoEm.UtcDateTime),
        ["rejection"] = BsonNull.Value,
        ["documentHash"] = modelo.DocumentHash,
        ["versaoDaChave"] = modelo.VersaoDaChave,
        ["contas"] = new BsonArray(),
        ["recursos"] = new BsonArray { new BsonDocument { ["tipo"] = "ACCOUNT", ["resourceId"] = $"conta-{i}", ["status"] = "AVAILABLE" } },
        ["gravadoEm"] = new BsonDateTime(modelo.AtualizadoEm.UtcDateTime),
    };

    /// <summary>Uma lista do contrato que gera as páginas na hora, sem guardar 600 mil objetos.</summary>
    private sealed class ListaGerada : IAsyncDisposable
    {
        private readonly int _total;
        private WebApplication? _app;
        private int _mudados;
        private DateTimeOffset _mudadosEm;

        private ListaGerada(int total) => _total = total;

        public Uri Endereco { get; private set; } = new("http://127.0.0.1/");

        public static async Task<ListaGerada> IniciarAsync(int total)
        {
            var lista = new ListaGerada(total);
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var app = builder.Build();
            app.MapGet("/consentimentos", (HttpContext contexto) => lista.Responder(contexto));
            await app.StartAsync();
            lista._app = app;
            lista.Endereco = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/') + "/consentimentos");
            return lista;
        }

        public void Mudar(int quantidade, DateTimeOffset em)
        {
            _mudados = quantidade;
            _mudadosEm = em;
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
            var pagina = int.Parse(contexto.Request.Query["pagina"].ToString(), CultureInfo.InvariantCulture);
            var tamanho = int.Parse(contexto.Request.Query["tamanho"].ToString(), CultureInfo.InvariantCulture);
            var soMudados = contexto.Request.Query.ContainsKey("atualizadoDesde");
            var total = soMudados ? _mudados : _total;
            var inicio = (pagina - 1) * tamanho;
            var dados = new JsonArray();
            for (var i = inicio; i < Math.Min(total, inicio + tamanho); i++)
            {
                var objeto = Fixtures.Objeto(
                    $"urn:carga:{i:D7}", Fixtures.BancoEstavel, "https://api.bancoestavel.exemplo", Fixtures.DocumentoDeJoao, "AUTHORISED",
                    soMudados ? _mudadosEm : Fixtures.Base, null, false);
                dados.Add(objeto);
            }

            var resposta = new JsonObject { ["data"] = dados, ["meta"] = new JsonObject { ["totalRecords"] = total } };
            if (inicio + tamanho < total)
            {
                var proxima = $"/consentimentos?pagina={pagina + 1}&tamanho={tamanho}";
                resposta["links"] = new JsonObject { ["next"] = soMudados ? proxima + "&atualizadoDesde=x" : proxima };
            }

            return Results.Text(resposta.ToJsonString(), "application/json");
        }
    }
}
