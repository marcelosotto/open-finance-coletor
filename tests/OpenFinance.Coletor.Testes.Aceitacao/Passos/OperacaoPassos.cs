using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Host.Operacao;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Infra.Saude;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>
/// <c>api-de-operacao.feature</c> (T029): o Host no papel <c>operacao</c>, em processo, contra o MongoDB e o Redis da
/// aceitação. Cada cenário tem o seu banco.
/// </summary>
[Binding]
public sealed class OperacaoPassos : IAsyncDisposable
{
    private const string Token = "token-de-servico-da-aceitacao";
    private const string BancoEstavel = "11111111-1111-4111-8111-111111111111";
    private const string BancoInstavel = "33333333-3333-4333-8333-333333333333";
    private const string BancoLento = "22222222-2222-4222-8222-222222222222";
    private static readonly string HashDeMariana1 = new('a', 64);
    private static readonly string HashDeMariana2 = new('b', 64);
    private static readonly string ContaDeMariana = new('c', 64);

    private readonly string _nome = $"operacao-{Guid.NewGuid():N}";
    private readonly RegistroDeLogs _logs = new();
    private WebApplicationFactory<Program>? _fabrica;
    private HttpClient? _cliente;
    private bool _semToken;
    private bool _semCorrelacao;
    private HttpResponseMessage? _resposta;
    private JsonNode? _corpo;

    private HttpClient Cliente => _cliente ?? throw new InvalidOperationException("o ambiente não subiu.");

    public async ValueTask DisposeAsync()
    {
        _resposta?.Dispose();
        _cliente?.Dispose();
        if (_fabrica is not null)
        {
            await _fabrica.DisposeAsync();
            await new MongoClient(await MongoDaAceitacao.ConexaoAsync()).DropDatabaseAsync(_nome);
        }
    }

    private async Task<IMongoDatabase> AmbienteAsync()
    {
        if (_fabrica is null)
        {
            var mongo = await MongoDaAceitacao.ConexaoAsync();
            var redis = await ConteineresDaColeta.RedisAsync();
            _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
            {
                web.UseEnvironment("Testes");
                web.UseSetting("Coletor:Papeis:0", "operacao");
                web.UseSetting("Coletor:Mongo:Conexao", mongo);
                web.UseSetting("Coletor:Mongo:Banco", _nome);
                web.UseSetting("Coletor:Redis:Conexao", redis);
                web.UseSetting("Coletor:Operacao:Token", Token);
                web.UseSetting("Coletor:Operacao:CanaisDeAlerta:0", "plataforma-de-alertas:plantao");
                web.UseSetting("Coletor:Operacao:Releitura", "00:00:00.200");
                if (_clickhouse is not null)
                {
                    web.UseSetting("Coletor:BaseDeTransacoes:Ligada", "true");
                    web.UseSetting("Coletor:BaseDeTransacoes:Url", _clickhouse.ToString());
                    web.UseSetting("Coletor:BaseDeTransacoes:Usuario", "coletor");
                    web.UseSetting("Coletor:BaseDeTransacoes:Senha", "coletor-local");
                    web.UseSetting("Coletor:BaseDeTransacoes:Banco", _bancoNoClickHouse);
                }
                web.ConfigureLogging(l => l.AddProvider(_logs).SetMinimumLevel(LogLevel.Trace));
            });
            _cliente = _fabrica.CreateClient();
            await Indices.CriarAsync(Banco, CancellationToken.None);
        }

        return Banco;
    }

    private IMongoDatabase Banco => _fabrica!.Services.GetRequiredService<IMongoClient>().GetDatabase(_nome);

    private async Task EnviarAsync(HttpMethod metodo, string rota, string? corpo = null, string? motivo = "mudança aprovada no back-office", string? ifMatch = null, string usuario = "helena", IReadOnlyDictionary<string, string>? extras = null)
    {
        await AmbienteAsync();
        using var pedido = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
        if (!_semToken)
        {
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        }

        pedido.Headers.Add("X-Usuario", usuario);
        pedido.Headers.Add("X-Perfil", "configuracao");
        if (!_semCorrelacao)
        {
            pedido.Headers.Add("X-Correlation-Id", Guid.NewGuid().ToString("D"));
        }

        if (motivo is not null)
        {
            pedido.Headers.Add("X-Motivo", motivo);
        }

        if (ifMatch is not null)
        {
            pedido.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        foreach (var (chave, valor) in extras ?? new Dictionary<string, string>())
        {
            pedido.Headers.Add(chave, valor);
        }

        if (corpo is not null)
        {
            pedido.Content = new StringContent(corpo, Encoding.UTF8, metodo == HttpMethod.Patch ? "application/merge-patch+json" : "application/json");
        }

        _resposta?.Dispose();
        _resposta = await Cliente.SendAsync(pedido);
        var texto = await _resposta.Content.ReadAsStringAsync();
        _corpo = texto.Length == 0 || texto[0] is not ('{' or '[') ? null : JsonNode.Parse(texto);
    }

    private int Status => (int)_resposta!.StatusCode;

    private async Task<string> EtagAsync(string secao)
    {
        await EnviarAsync(HttpMethod.Get, $"/api/v1/configuracao/{secao}", motivo: null);
        return _resposta!.Headers.ETag!.Tag;
    }

    private async Task ConsentimentoAsync(string consentId, string org, string hash, string versao, string estado = "AUTHORISED", string? conta = null, BsonDocument? rejection = null) =>
        await (await AmbienteAsync()).GetCollection<BsonDocument>(ColecoesDaColeta.Consentimentos).InsertOneAsync(new BsonDocument
        {
            ["_id"] = consentId,
            ["serverOrgId"] = org,
            ["endpointUriPrefix"] = "http://banco.local",
            ["estado"] = estado,
            ["permissoes"] = new BsonArray { "ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ" },
            ["atualizadoEm"] = new BsonDateTime(DateTime.UtcNow),
            ["rejection"] = (BsonValue?)rejection ?? BsonNull.Value,
            ["documentHash"] = hash,
            ["versaoDaChave"] = versao,
            ["contas"] = conta is null ? new BsonArray() : new BsonArray { new BsonDocument { ["accountId"] = "conta-mariana", ["accountHash"] = conta } },
            ["recursos"] = new BsonArray { new BsonDocument { ["tipo"] = "ACCOUNT", ["resourceId"] = "conta-mariana", ["status"] = "AVAILABLE" } },
        });

    private async Task FluxoAsync(string id, string org, string consentId, string estado, DateTime? vencimento = null, BsonDocument? extras = null) =>
        await (await AmbienteAsync()).GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).InsertOneAsync(new BsonDocument
        {
            ["_id"] = id,
            ["transmissora"] = org,
            ["consentId"] = consentId,
            ["familia"] = "contas",
            ["resourceId"] = "conta-mariana",
            ["fluxo"] = "transacoes",
            ["estado"] = estado,
            ["periodicidade"] = "P1D",
            ["proximoVencimento"] = new BsonDateTime(vencimento ?? DateTime.UtcNow.AddHours(1)),
            ["falhasSeguidas"] = estado == "em_quarentena" ? 5 : 0,
            ["leaseDono"] = BsonNull.Value,
            ["leaseAte"] = BsonNull.Value,
        }.Merge(extras ?? new BsonDocument(), overwriteExistingElements: true));

    private static async Task EsperarAsync(Func<bool> condicao)
    {
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (!condicao() && DateTime.UtcNow < limite)
        {
            await Task.Delay(100);
        }
    }

    // ---------- RN85 e RN86

    [Given("um pedido sem token de serviço")]
    public void DadoSemToken() => _semToken = true;

    [Given(@"^um pedido do BFF sem ""X-Correlation-Id""$")]
    public void DadoSemCorrelacao() => _semCorrelacao = true;

    [When(@"^ele chama ""GET (.+)""$")]
    public Task QuandoEleChama(string rota) => EnviarAsync(HttpMethod.Get, rota, motivo: null);

    [When(@"^a orquestração chama ""GET (.+)""$")]
    public async Task QuandoAOrquestracaoChama(string rota)
    {
        _semToken = true;
        await EnviarAsync(HttpMethod.Get, rota, motivo: null);
    }

    [Then(@"^a resposta deve ser (\d+) em ""(.+)""$")]
    public void EntaoRespostaEm(int status, string tipo)
    {
        Assert.Equal(status, Status);
        Assert.Equal(tipo, _resposta!.Content.Headers.ContentType?.MediaType);
    }

    [Then(@"^a resposta deve ser (\d+) se o MongoDB e o Redis respondem$")]
    public void EntaoProntidao(int status) => Assert.Equal(status, Status);

    [Then(@"^a resposta deve trazer um ""X-Correlation-Id"" novo$")]
    public void EntaoCorrelacaoNova() => Assert.True(Guid.TryParse(_resposta!.Headers.GetValues("X-Correlation-Id").Single(), out _));

    [Given(@"^que o BFF manda ""PUT (.+)"" sem ""X-Motivo""$")]
    public async Task DadoPutSemMotivo(string rota)
    {
        var etag = await EtagAsync(rota.Split('/')[^1]);
        await EnviarAsync(HttpMethod.Put, rota, """{"tetoDaColetaPct":15,"paradaPeloTotalPct":70}""", motivo: null, ifMatch: etag);
    }

    [Then(@"^a resposta deve ser (\d+) com o campo ""(.+)"" em ""errors""$")]
    public void EntaoErroNoCampo(int status, string campo)
    {
        Assert.Equal(status, Status);
        Assert.Contains(_corpo!["errors"]!.AsArray(), e => e!["campo"]!.GetValue<string>() == campo);
    }

    [Then(@"^a resposta deve ser (\d+)$")]
    public void EntaoStatus(int status) => Assert.Equal(status, Status);

    // ---------- RN87 e RN34

    [Given(@"^que a seção ""(.+)"" está com o ETag ""(\d+)""$")]
    public async Task DadoSecaoNaVersao(string secao, long versao)
    {
        await EtagAsync(secao);
        await Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Configuracao)
            .UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("_id", secao), Builders<BsonDocument>.Update.Set("versao", versao));
    }

    [When(@"^o BFF manda o ""PUT"" com ""If-Match"" ""(\d+)""$")]
    public Task QuandoPutComVersao(string versao) =>
        EnviarAsync(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":15,"paradaPeloTotalPct":70}""", ifMatch: $"\"{versao}\"");

    [When(@"^o BFF manda o ""PUT"" com nenhum ""If-Match""$")]
    public Task QuandoPutSemVersao() => EnviarAsync(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":15,"paradaPeloTotalPct":70}""");

    [When(@"^o BFF manda ""tetoDaColetaPct"" (\d+) e ""paradaPeloTotalPct"" (\d+)$")]
    public async Task QuandoMandaACota(int teto, int parada) =>
        await EnviarAsync(HttpMethod.Put, "/api/v1/configuracao/cota", $$"""{"tetoDaColetaPct":{{teto}},"paradaPeloTotalPct":{{parada}}}""", ifMatch: await EtagAsync("cota"));

    [Given(@"^que Helena propôs e Otávio aprovou o teto da coleta em (\d+)%$")]
    public Task DadoPropostaAprovada(int teto) => EtagAsync("cota");

    [When(@"^o BFF aplica com ""X-Usuario"" ""(.+)"", ""X-Aprovador"" ""(.+)"" e ""X-Proposta-Id"" ""(.+)""$")]
    public async Task QuandoAplica(string usuario, string aprovador, string proposta) =>
        await EnviarAsync(
            HttpMethod.Put,
            "/api/v1/configuracao/cota",
            """{"tetoDaColetaPct":15,"paradaPeloTotalPct":70}""",
            motivo: "teto menor no fim do mês",
            ifMatch: await EtagAsync("cota"),
            usuario: usuario,
            extras: new Dictionary<string, string> { ["X-Aprovador"] = aprovador, ["X-Proposta-Id"] = proposta });

    [Then(@"^o histórico deve ter o antes (\d+), o depois (\d+), o motivo, ""(.+)"" e ""(.+)""$")]
    public async Task EntaoHistorico(int antes, int depois, string aprovador, string proposta)
    {
        Assert.Equal(200, Status);
        await EnviarAsync(HttpMethod.Get, "/api/v1/configuracao/historico?secao=cota", motivo: null);
        var ultima = _corpo!["itens"]![0]!;
        Assert.Equal(antes, ultima["antes"]!["tetoDaColetaPct"]!.GetValue<double>());
        Assert.Equal(depois, ultima["depois"]!["tetoDaColetaPct"]!.GetValue<double>());
        Assert.Equal("teto menor no fim do mês", ultima["motivo"]!.GetValue<string>());
        Assert.Equal(aprovador, ultima["aprovador"]!.GetValue<string>());
        Assert.Equal(proposta, ultima["propostaId"]!.GetValue<string>());
    }

    [Given(@"^que o BFF baixou o teto da coleta para (\d+)%$")]
    public async Task DadoTetoBaixado(int teto)
    {
        await EnviarAsync(HttpMethod.Put, "/api/v1/configuracao/cota", $$"""{"tetoDaColetaPct":{{teto}},"paradaPeloTotalPct":70}""", ifMatch: await EtagAsync("cota"));
        Assert.Equal(200, Status);
    }

    [When(@"^passam 30 s$")]
    public async Task QuandoPassam30s()
    {
        var viva = _fabrica!.Services.GetRequiredService<ConfiguracaoViva>();
        var gravadas = await Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Configuracao).Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
        await EsperarAsync(() => gravadas.All(g => !Secoes.Existe(g["_id"].AsString) || g["_id"].AsString == Secoes.Fluxos || viva.Versao(g["_id"].AsString) == g["versao"].ToInt64()));
    }

    [Then(@"^a coleta deve parar ao chegar em (\d+)% da cota$")]
    public void EntaoColetaParaNoTeto(int teto)
    {
        var opcoes = _fabrica!.Services.GetRequiredService<OpcoesDaColetaAtiva>();
        Assert.Equal(teto / 100.0, opcoes.Cota.TetoDaColeta, 6);
        Assert.Equal(teto * 10, TetosDaCota.DaColeta(1000, opcoes.Cota.TetoDaColeta));
    }

    // ---------- UC16, RN88

    [Given(@"^o ""documentHash"" de Mariana nas versões 1 e 2 da chave$")]
    public async Task DadoMarianaNasDuasVersoes()
    {
        await ConsentimentoAsync("c-mariana-estavel", BancoEstavel, HashDeMariana1, "1");
        await ConsentimentoAsync("c-mariana-estavel-2", BancoEstavel, HashDeMariana2, "2");
        await (await AmbienteAsync()).GetCollection<BsonDocument>("transmissoras")
            .InsertOneAsync(new BsonDocument { ["_id"] = BancoEstavel, ["nome"] = "Banco Estável", ["ativa"] = true, ["versao"] = 1L });
    }

    [When(@"^o BFF chama ""POST /api/v1/consentimentos/consultas"" com os dois$")]
    public Task QuandoConsultaComOsDois() =>
        EnviarAsync(HttpMethod.Post, "/api/v1/consentimentos/consultas", $$"""{"documentHashes":[{"hash":"{{HashDeMariana1}}","hmacKeyVersion":"1"},{"hash":"{{HashDeMariana2}}","hmacKeyVersion":"2"}]}""", motivo: null);

    [Then(@"^a resposta deve trazer o consentimento de Mariana com o Banco Estável$")]
    public void EntaoConsentimentoDeMariana()
    {
        Assert.Equal(200, Status);
        var itens = _corpo!["itens"]!.AsArray();
        Assert.Equal(2, itens.Count);
        Assert.All(itens, i => Assert.Equal("Banco Estável", i!["transmissora"]!["nome"]!.GetValue<string>()));
    }

    [Then(@"^nenhum log nem trace deve conter o ""documentHash""$")]
    public void EntaoNadaNoLog()
    {
        Assert.NotEmpty(_logs.Registros);
        Assert.DoesNotContain(_logs.Registros, r => r.Mensagem.Contains(HashDeMariana1, StringComparison.Ordinal) || r.Mensagem.Contains(HashDeMariana2, StringComparison.Ordinal));
        Assert.DoesNotContain(HashDeMariana1, _resposta!.RequestMessage!.RequestUri!.ToString(), StringComparison.Ordinal);
    }

    [Given(@"^que o recurso da conta de Mariana tem o ""accountHash"" gravado$")]
    public async Task DadoContaDeMariana()
    {
        await ConsentimentoAsync("c-mariana-conta", BancoEstavel, HashDeMariana1, "1", conta: ContaDeMariana);
        await FluxoAsync("f-transacoes-mariana", BancoEstavel, "c-mariana-conta", "ativo");
    }

    [When(@"^o BFF consulta por ""accountHashes""$")]
    public Task QuandoConsultaPelaConta() =>
        EnviarAsync(HttpMethod.Post, "/api/v1/consentimentos/consultas", $$"""{"accountHashes":[{"hash":"{{ContaDeMariana}}","hmacKeyVersion":"1"}]}""", motivo: null);

    [Then(@"^a resposta deve trazer o consentimento, o recurso e o fluxo de transações$")]
    public void EntaoConsentimentoRecursoEFluxo()
    {
        var item = _corpo!["itens"]!.AsArray().Single()!;
        Assert.Equal("c-mariana-conta", item["consentId"]!.GetValue<string>());
        Assert.Equal("conta-mariana", item["recursos"]![0]!["resourceId"]!.GetValue<string>());
        Assert.Equal("transacoes", item["fluxos"]![0]!["fluxo"]!.GetValue<string>());
    }

    [Given(@"^que o consentimento de Mariana com o Banco Instável foi revogado pela cliente$")]
    public Task DadoRevogado() =>
        ConsentimentoAsync("c-mariana-instavel", BancoInstavel, HashDeMariana1, "1", "REJECTED", rejection: new BsonDocument { ["rejectedBy"] = "USER", ["reasonCode"] = "CUSTOMER_MANUALLY_REVOKED" });

    [When(@"^o BFF consulta pelo ""consentId""$")]
    public Task QuandoConsultaPeloConsentId() =>
        EnviarAsync(HttpMethod.Post, "/api/v1/consentimentos/consultas", """{"consentId":"c-mariana-instavel"}""", motivo: null);

    [Then(@"^a resposta deve ter ""status"" ""(.+)"" e ""rejection"" com ""rejectedBy"" ""(.+)"" e ""reason.code"" ""(.+)""$")]
    public void EntaoRejeicaoOficial(string status, string por, string codigo)
    {
        var item = _corpo!["itens"]![0]!;
        Assert.Equal(status, item["status"]!.GetValue<string>());
        Assert.Equal(por, item["rejection"]!["rejectedBy"]!.GetValue<string>());
        Assert.Equal(codigo, item["rejection"]!["reason"]!["code"]!.GetValue<string>());
    }

    [When(@"^o BFF manda ""documentHashes"" e ""consentId"" no mesmo pedido$")]
    public Task QuandoDoisCriterios() =>
        EnviarAsync(HttpMethod.Post, "/api/v1/consentimentos/consultas", $$"""{"consentId":"c-1","documentHashes":[{"hash":"{{HashDeMariana1}}","hmacKeyVersion":"1"}]}""", motivo: null);

    // ---------- RN55

    [Given(@"^que o fluxo ""(.+)"" está em quarentena e o fluxo ""(.+)"" já voltou a ""ativo""$")]
    public async Task DadoFluxos(string quarentena, string ativo)
    {
        await FluxoAsync(quarentena, BancoEstavel, "c-1", "em_quarentena");
        await FluxoAsync(ativo, BancoEstavel, "c-1", "ativo");
    }

    [When(@"^o BFF reativa ""(.+)"", ""(.+)"" e ""(.+)"" com motivo$")]
    public Task QuandoReativa(string a, string b, string c) =>
        EnviarAsync(HttpMethod.Post, "/api/v1/fluxos/reativacoes", $$"""{"fluxoIds":["{{a}}","{{b}}","{{c}}"]}""", motivo: "janela fora do ar encerrada");

    [Then(@"^""(.+)"" deve voltar com ""(.+)""$")]
    public void EntaoResultado(string fluxo, string resultado) =>
        Assert.Contains(_corpo!["resultados"]!.AsArray(), r => r!["fluxoId"]!.GetValue<string>() == fluxo && r["resultado"]!.GetValue<string>() == resultado);

    // ---------- C-08

    [Given(@"^que o Banco Estável está cadastrado$")]
    public async Task DadoCadastrado()
    {
        await EnviarAsync(HttpMethod.Post, "/api/v1/transmissoras", $$"""{"organisationId":"{{BancoEstavel}}","nome":"Banco Estável"}""");
        Assert.Equal(201, Status);
    }

    [When(@"^o BFF cadastra de novo o mesmo ""organisationId""$")]
    public Task QuandoCadastraDeNovo() =>
        EnviarAsync(HttpMethod.Post, "/api/v1/transmissoras", $$"""{"organisationId":"{{BancoEstavel}}","nome":"Banco Estável"}""");

    [Given(@"^que o Banco Lento tem fluxos vencidos$")]
    public async Task DadoBancoLentoComVencidos()
    {
        await FluxoAsync("f-lento-1", BancoLento, "c-lento", "ativo", DateTime.UtcNow.AddMinutes(-90));
        await EnviarAsync(HttpMethod.Post, "/api/v1/transmissoras", $$"""{"organisationId":"{{BancoLento}}","nome":"Banco Lento"}""");
    }

    [When(@"^o BFF muda o Banco Lento para ""ativa"" falso$")]
    public async Task QuandoDesligaOBancoLento()
    {
        await EnviarAsync(HttpMethod.Patch, $"/api/v1/transmissoras/{BancoLento}", """{"ativa":false}""", ifMatch: "\"1\"");
        Assert.Equal(200, Status);
        var viva = _fabrica!.Services.GetRequiredService<ConfiguracaoViva>();
        await EsperarAsync(() => viva.Desligada(BancoLento));
    }

    [Then(@"^nenhum fluxo do Banco Lento deve entrar no próximo claim$")]
    public async Task EntaoForaDoClaim()
    {
        var execucao = new ExecucaoFalsa();
        var laco = new LacoDaTransmissora(
            BancoLento, new RepositorioDeFluxosMongo(Banco), execucao, new RegrasDoAgendamento(), new IdentidadeDaInstancia("aceitacao"),
            new MetricasDaColeta(), TimeProvider.System, NullLogger.Instance, viva: _fabrica!.Services.GetRequiredService<ConfiguracaoViva>());

        Assert.Equal(0, await laco.CicloAsync(CancellationToken.None));
        Assert.Empty(execucao.Execucoes);
        var fluxo = await Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).Find(Builders<BsonDocument>.Filter.Eq("_id", "f-lento-1")).FirstAsync();
        Assert.True(fluxo["leaseDono"].IsBsonNull);
    }

    // ---------- RN94 (spec 009)

    private const string BancoAlfa = "44444444-4444-4444-8444-444444444444";
    private static readonly BsonDocument NaFila = new() { ["consentimentoAutorizado"] = true, ["recursoDisponivel"] = true };

    private static string Id(JsonNode? item) => item!["fluxoId"]!.GetValue<string>();

    private JsonNode Linha(string organisationId) =>
        _corpo!["itens"]!.AsArray().Single(i => i!["organisationId"]!.GetValue<string>() == organisationId)!;

    private async Task CadastrarAsync(string organisationId, string nome, bool ativa = true)
    {
        await EnviarAsync(HttpMethod.Post, "/api/v1/transmissoras", $$"""{"organisationId":"{{organisationId}}","nome":"{{nome}}","ativa":{{(ativa ? "true" : "false")}}}""");
        Assert.Equal(201, Status);
    }

    [Given(@"^fluxos ""ativo"", ""desligado"", ""em_quarentena"" e ""bloqueado"" do Banco Estável e do Banco Lento$")]
    public async Task DadoFluxosNosQuatroEstados()
    {
        await FluxoAsync("e-ativo", BancoEstavel, "c-1", "ativo");
        await FluxoAsync("e-desligado", BancoEstavel, "c-1", "desligado", extras: new BsonDocument("motivo", "fluxo_desligado"));
        await FluxoAsync("l-ativo", BancoLento, "c-2", "ativo");
        await FluxoAsync("l-quarentena", BancoLento, "c-2", "em_quarentena", extras: new BsonDocument("motivo", "falhas_seguidas"));
        await FluxoAsync("l-bloqueado", BancoLento, "c-2", "bloqueado", extras: new BsonDocument("motivo", "consentimento_revogado"));
    }

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" sem ""estado""$")]
    public Task QuandoListaTodos() => EnviarAsync(HttpMethod.Get, "/api/v1/fluxos", motivo: null);

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" com ""estado"" ""(.+)"" e o Banco Lento$")]
    public Task QuandoListaPorEstadoEBanco(string estado) => EnviarAsync(HttpMethod.Get, $"/api/v1/fluxos?estado={estado}&transmissora={BancoLento}", motivo: null);

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" com ""estado"" ""(.+)""$")]
    public Task QuandoListaPorEstado(string estado) => EnviarAsync(HttpMethod.Get, $"/api/v1/fluxos?estado={estado}", motivo: null);

    [Then(@"^a resposta deve trazer os fluxos nos quatro estados$")]
    public void EntaoQuatroEstados()
    {
        Assert.Equal(200, Status);
        var itens = _corpo!["itens"]!.AsArray();
        Assert.Equal(5, itens.Count);
        Assert.Equal(["ativo", "bloqueado", "desligado", "em_quarentena"], itens.Select(i => i!["estado"]!.GetValue<string>()).Distinct().Order(StringComparer.Ordinal));
    }

    [Then(@"^o fluxo desligado deve vir com o ""motivo"" ""(.+)""$")]
    public void EntaoMotivoDoDesligado(string motivo) =>
        Assert.Equal(motivo, _corpo!["itens"]!.AsArray().Single(i => Id(i) == "e-desligado")!["motivo"]!.GetValue<string>());

    [Then(@"^a resposta deve trazer só os fluxos ativos do Banco Lento$")]
    public void EntaoSoAtivosDoLento()
    {
        Assert.Equal(200, Status);
        Assert.Equal(["l-ativo"], _corpo!["itens"]!.AsArray().Select(Id));
    }

    [Given(@"^fluxos ativos do Banco Lento vencidos há (\d+) e há (\d+) minutos e um do Banco Estável que vence daqui a 1 hora$")]
    public async Task DadoFluxosAtrasados(int maisAntigo, int maisNovo)
    {
        await FluxoAsync("a-novo", BancoLento, "c-2", "ativo", DateTime.UtcNow.AddMinutes(-maisNovo));
        await FluxoAsync("b-antigo", BancoLento, "c-2", "ativo", DateTime.UtcNow.AddMinutes(-maisAntigo));
        await FluxoAsync("c-em-dia", BancoEstavel, "c-1", "ativo", DateTime.UtcNow.AddHours(1));
    }

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" só com os atrasados e ""ordem"" ""(.+)""$")]
    public Task QuandoListaAtrasados(string ordem) => EnviarAsync(HttpMethod.Get, $"/api/v1/fluxos?atrasados=true&ordem={ordem}", motivo: null);

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" com ""consentId"" ""(.+)"" e ""resourceId"" ""(.+)""$")]
    public Task QuandoListaPorConsentimentoERecurso(string consentId, string resourceId) =>
        EnviarAsync(HttpMethod.Get, $"/api/v1/fluxos?consentId={consentId}&resourceId={resourceId}", motivo: null);

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" com ""ordem"" ""(.+)""$")]
    public Task QuandoListaNaOrdem(string ordem) => EnviarAsync(HttpMethod.Get, $"/api/v1/fluxos?ordem={ordem}", motivo: null);

    [Then(@"^a resposta deve trazer os dois fluxos do Banco Lento, o mais atrasado primeiro$")]
    public void EntaoAtrasadosEmOrdem()
    {
        Assert.Equal(200, Status);
        Assert.Equal(["b-antigo", "a-novo"], _corpo!["itens"]!.AsArray().Select(Id));
    }

    [Then(@"^cada fluxo deve vir com a ""periodicidade"" ""(.+)""$")]
    public void EntaoPeriodicidade(string periodicidade) =>
        Assert.All(_corpo!["itens"]!.AsArray(), i => Assert.Equal(periodicidade, i!["periodicidade"]!.GetValue<string>()));

    [Then(@"^a resposta deve trazer só os fluxos do consentimento ""(.+)""$")]
    public void EntaoSoDoConsentimento(string consentId)
    {
        Assert.Equal(200, Status);
        Assert.Equal(["l-ativo", "l-bloqueado", "l-quarentena"], _corpo!["itens"]!.AsArray().Select(Id));
        Assert.All(_corpo!["itens"]!.AsArray(), i => Assert.Equal(consentId, i!["consentId"]!.GetValue<string>()));
    }

    [Given(@"^que o Banco Estável está cadastrado e tem 3 fluxos ativos e 1 em quarentena$")]
    public async Task DadoEstavelComFluxos()
    {
        await CadastrarAsync(BancoEstavel, "Banco Estável");
        for (var i = 1; i <= 3; i++)
        {
            await FluxoAsync($"e-{i}", BancoEstavel, "c-1", "ativo", extras: NaFila);
        }

        await FluxoAsync("e-4", BancoEstavel, "c-1", "em_quarentena", DateTime.UtcNow.AddHours(-2), extras: NaFila);
    }

    [Given(@"^que o Banco Lento não está cadastrado e tem 2 fluxos ativos vencidos há (\d+) minutos e 1 bloqueado$")]
    public async Task DadoLentoComVencidos(int minutos)
    {
        await FluxoAsync("l-1", BancoLento, "c-2", "ativo", DateTime.UtcNow.AddMinutes(-minutos).AddSeconds(-20), extras: NaFila);
        await FluxoAsync("l-2", BancoLento, "c-2", "ativo", DateTime.UtcNow.AddMinutes(-5), extras: NaFila);
        await FluxoAsync("l-3", BancoLento, "c-2", "bloqueado", extras: NaFila);
    }

    [Given(@"^que o Banco Alfa está cadastrado e desligado, sem fluxos$")]
    public Task DadoAlfaDesligado() => CadastrarAsync(BancoAlfa, "Banco Alfa", ativa: false);

    [When(@"^o BFF lê ""GET /api/v1/fluxos/resumo""$")]
    public Task QuandoLeOResumo() => EnviarAsync(HttpMethod.Get, "/api/v1/fluxos/resumo", motivo: null);

    [Then(@"^o Banco Estável deve vir com o nome cadastrado, (\d+) fluxos, (\d+) ativos, (\d+) em quarentena e nenhum vencido$")]
    public void EntaoEstavel(long total, long ativos, long quarentena)
    {
        Assert.Equal(200, Status);
        var linha = Linha(BancoEstavel);
        Assert.Equal("Banco Estável", linha["nome"]!.GetValue<string>());
        Assert.Equal(total, linha["total"]!.GetValue<long>());
        Assert.Equal(ativos, linha["ativos"]!.GetValue<long>());
        Assert.Equal(quarentena, linha["emQuarentena"]!.GetValue<long>());
        Assert.Equal(0, linha["vencidos"]!.GetValue<long>());
    }

    [Then(@"^o Banco Lento deve vir pelo ""organisationId"", ativo, com (\d+) fluxos, (\d+) vencidos, (\d+) bloqueado e (\d+) minutos de atraso$")]
    public void EntaoLento(long total, long vencidos, long bloqueados, long atraso)
    {
        var linha = Linha(BancoLento);
        Assert.Equal(BancoLento, linha["nome"]!.GetValue<string>());
        Assert.True(linha["ativa"]!.GetValue<bool>());
        Assert.Equal(total, linha["total"]!.GetValue<long>());
        Assert.Equal(vencidos, linha["vencidos"]!.GetValue<long>());
        Assert.Equal(bloqueados, linha["bloqueados"]!.GetValue<long>());
        Assert.InRange(linha["atrasoMinutos"]!.GetValue<long>(), atraso, atraso + 1);
    }

    [Then(@"^o Banco Alfa deve vir com ""ativa"" falso e todos os números em zero$")]
    public void EntaoAlfa()
    {
        var linha = Linha(BancoAlfa);
        Assert.False(linha["ativa"]!.GetValue<bool>());
        foreach (var campo in new[] { "total", "ativos", "desligados", "emQuarentena", "bloqueados", "vencidos", "atrasoMinutos" })
        {
            Assert.Equal(0, linha[campo]!.GetValue<long>());
        }
    }

    [Then(@"^os totais devem somar (\d+) fluxos e (\d+) vencidos$")]
    public void EntaoTotais(long total, long vencidos)
    {
        Assert.Equal(total, _corpo!["totais"]!["total"]!.GetValue<long>());
        Assert.Equal(vencidos, _corpo!["totais"]!["vencidos"]!.GetValue<long>());
    }

    // ---------- RN89

    [Given(@"^um alerta ""(.+)"" de severidade (crítica|alta|média)$")]
    public async Task DadoAlerta(string alerta, string severidade)
    {
        // A severidade do guia de operação vira o nível da plataforma na gravação do alerta (RN89, spec 007).
        var nivel = severidade switch { "crítica" => "vermelho", "alta" => "amarelo", _ => "informativo" };
        await (await AmbienteAsync()).GetCollection<BsonDocument>("alertas").InsertOneAsync(new BsonDocument
        {
            ["_id"] = $"alerta-{Guid.NewGuid():N}",
            ["tipo"] = alerta,
            ["nivel"] = nivel,
            ["estado"] = "aberto",
            ["transmissora"] = BsonNull.Value,
            ["detalhe"] = alerta,
            ["abertoEm"] = new BsonDateTime(DateTime.UtcNow),
            ["resolvidoEm"] = BsonNull.Value,
        });
    }

    [When(@"^o BFF lista ""GET /api/v1/alertas""$")]
    public Task QuandoListaAlertas() => EnviarAsync(HttpMethod.Get, "/api/v1/alertas", motivo: null);

    [Then(@"^o alerta deve vir com ""nivel"" ""(.+)""$")]
    public void EntaoNivel(string nivel) => Assert.Equal(nivel, _corpo!["itens"]![0]!["nivel"]!.GetValue<string>());

    [When(@"^o BFF manda na seção ""destinos-de-alerta"" o canal ""(.+)""$")]
    public async Task QuandoCanal(string canal) =>
        await EnviarAsync(HttpMethod.Put, "/api/v1/configuracao/destinos-de-alerta", $$"""{"vermelho":["{{canal}}"],"amarelo":[],"informativo":[]}""", ifMatch: await EtagAsync("destinos-de-alerta"));

    // ---------- RN74a

    [Given(@"^que o BFF mudou a seção ""filtro-mqd""$")]
    public async Task DadoFiltroMudado()
    {
        await EnviarAsync(
            HttpMethod.Put,
            "/api/v1/configuracao/filtro-mqd",
            """{"metodos":["GET","POST"],"statusDe":200,"statusAte":404,"corpoNaoVazio":true,"soEndpointDoCatalogo":true}""",
            ifMatch: await EtagAsync("filtro-mqd"));
        Assert.Equal(200, Status);
    }

    [Then(@"^o gateway deve usar o filtro novo, sem reiniciar$")]
    public void EntaoGatewayUsaOFiltroNovo()
    {
        var servicos = _fabrica!.Services;
        var filtro = new FiltroMqdVivo(servicos.GetRequiredService<ConfiguracaoViva>(), new MonitorFixo(new OpcoesDoFiltroMqd())).Atual;

        Assert.Equal(404, filtro.StatusAte);
        Assert.Contains("POST", filtro.Metodos);
        Assert.True(FiltroDoMqd.Passa(filtro, "POST", 404, 10, true));
        Assert.Equal("filtro-mqd:2", filtro.Versao);
    }

    // ---------- Zoom dos erros (RN95, RN96)

    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";
    private readonly string _bancoDelta = Guid.NewGuid().ToString("D");

    private readonly string _bancoNoClickHouse = $"t{Guid.NewGuid():N}";
    private Uri? _clickhouse;

    /// <summary>
    /// Liga a base de transações num ClickHouse do Testcontainers, com um banco só do cenário, e cria as tabelas. Tem de
    /// vir antes de o Host subir (ADR-012).
    /// </summary>
    private async Task ComClickHouseAsync()
    {
        if (_clickhouse is not null)
        {
            return;
        }

        if (_fabrica is not null)
        {
            throw new InvalidOperationException("o ClickHouse precisa ser ligado antes de o Host subir.");
        }

        _clickhouse = await ConteineresDaColeta.ClickHouseAsync();
        using var cliente = new HttpClient();
        using var metricas = new MetricasDaColeta();
        await new BaseDeTransacoesClickHouse(cliente, OpcoesDoClickHouse(), metricas, NullLogger<BaseDeTransacoesClickHouse>.Instance).CriarAsync(CancellationToken.None);
    }

    private OpcoesDaBaseDeTransacoes OpcoesDoClickHouse() =>
        new() { Ligada = true, Url = _clickhouse, Usuario = "coletor", Senha = "coletor-local", Banco = _bancoNoClickHouse };

    /// <summary>As execuções num INSERT só, no formato que a coleta grava.</summary>
    private async Task InserirExecucoesAsync(IEnumerable<ExecucaoRegistrada> execucoes)
    {
        using var cliente = new HttpClient();
        var corpo = string.Concat(execucoes.Select(BaseDeTransacoesClickHouse.LinhaDaExecucao));
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(_clickhouse!, "?query=" + Uri.EscapeDataString($"INSERT INTO {_bancoNoClickHouse}.{BaseDeTransacoesClickHouse.TabelaDeExecucoes} FORMAT JSONEachRow")))
        {
            Content = new StringContent(corpo, Encoding.UTF8),
        };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("coletor:coletor-local")));
        using var resposta = await cliente.SendAsync(pedido);
        resposta.EnsureSuccessStatusCode();
    }

    private static IEnumerable<ExecucaoRegistrada> Execucoes(int quantas, string org, string familia, string fluxo, string endpoint, string desfecho, string? codigo, DateTimeOffset em) =>
        Enumerable.Range(0, quantas).Select(i => new ExecucaoRegistrada(
            em.AddMilliseconds(-i), $"{org}:{familia}:r-{i}:{fluxo}", org, familia, fluxo, endpoint, "c-d", $"r-{i}", desfecho, codigo, PoliticaDeDesfecho.ContaFalha(desfecho), $"corr-{i}", null));

    [Given(@"^que na última hora o Banco Delta teve (\d+) coletas com 500 e (\d+) com sucesso nas transações da conta, e (\d+) com 202 em preparação nos recursos$")]
    public async Task DadoErrosNaUltimaHora(int com500, int sucesso, int preparacao)
    {
        await ComClickHouseAsync();
        await AmbienteAsync();
        await CadastrarAsync(_bancoDelta, "Banco Delta");
        var agora = DateTimeOffset.UtcNow.AddSeconds(-5);
        await InserirExecucoesAsync(
            Execucoes(com500, _bancoDelta, "contas", "transacoes", Transacoes, "falha_transitoria", "500", agora)
                .Concat(Execucoes(sucesso, _bancoDelta, "contas", "transacoes", Transacoes, "sucesso", null, agora))
                .Concat(Execucoes(preparacao, _bancoDelta, "recursos", "recursos", "/open-banking/resources/v3/resources", "em_preparacao", "202", agora))
                .Concat(Execucoes(7, _bancoDelta, "contas", "transacoes", Transacoes, "falha_transitoria", "500", agora.AddHours(-2))));
    }

    [Given(@"^(\d+) fluxos de transações do Banco Delta estão com o último desfecho 500$")]
    public async Task DadoFluxosCom500(int quantidade)
    {
        for (var i = 0; i < quantidade; i++)
        {
            await FluxoAsync($"d-{i}", _bancoDelta, "c-d", "ativo", extras: new BsonDocument { ["ultimoDesfecho"] = "falha_transitoria", ["ultimoCodigoDeErro"] = "500", ["falhasSeguidas"] = 1 });
        }
    }

    [When(@"^o BFF lê ""GET /api/v1/erros"" do Banco Delta$")]
    public Task QuandoLeOsErros() => EnviarAsync(HttpMethod.Get, $"/api/v1/erros?transmissora={_bancoDelta}", motivo: null);

    [When(@"^o BFF lê ""GET /api/v1/erros"" com ""horas"" ""(.+)""$")]
    public Task QuandoLeOsErrosEm(string horas) => EnviarAsync(HttpMethod.Get, $"/api/v1/erros?horas={horas}", motivo: null);

    [Then(@"^o primeiro erro deve ser o 500 das transações da conta, com (\d+) ocorrências, (\d+) fluxos afetados e a regra ""(.+)""$")]
    public void EntaoPrimeiroErro(long ocorrencias, long afetados, string regra)
    {
        Assert.Equal(200, Status);
        var primeiro = _corpo!["itens"]!.AsArray()[0]!;
        Assert.Equal("Banco Delta", primeiro["nome"]!.GetValue<string>());
        Assert.Equal("contas", primeiro["familia"]!.GetValue<string>());
        Assert.Equal(Transacoes, primeiro["endpoint"]!.GetValue<string>());
        Assert.Equal("500", primeiro["codigo"]!.GetValue<string>());
        Assert.Equal(ocorrencias, primeiro["ocorrencias"]!.GetValue<long>());
        Assert.Equal(afetados, primeiro["fluxosAfetados"]!.GetValue<long>());
        Assert.Equal(regra, primeiro["regra"]!.GetValue<string>());
        Assert.True(primeiro["contaFalha"]!.GetValue<bool>());
        Assert.True(primeiro["aindaAcontecendo"]!.GetValue<bool>());
        Assert.False(string.IsNullOrWhiteSpace(primeiro["explicacao"]!.GetValue<string>()));
    }

    [Then(@"^o 202 em preparação deve vir sem contar falha, com a regra ""(.+)""$")]
    public void EntaoPreparacao(string regra)
    {
        var item = _corpo!["itens"]!.AsArray().Single(i => i!["desfecho"]!.GetValue<string>() == "em_preparacao")!;
        Assert.False(item["contaFalha"]!.GetValue<bool>());
        Assert.Equal(regra, item["regra"]!.GetValue<string>());
    }

    [Then(@"^os totais devem ter (\d+) coletas e (\d+) com falha$")]
    public void EntaoTotaisDosErros(long coletas, long comFalha)
    {
        Assert.Equal(coletas, _corpo!["totais"]!["coletas"]!.GetValue<long>());
        Assert.Equal(comFalha, _corpo!["totais"]!["comFalha"]!.GetValue<long>());
    }

    [When(@"^o BFF lê ""GET /api/v1/erros/evolucao"" do 500 do Banco Delta em (\d+) horas$")]
    public Task QuandoLeAEvolucao(int horas) =>
        EnviarAsync(HttpMethod.Get, $"/api/v1/erros/evolucao?transmissora={_bancoDelta}&familia=contas&fluxo=transacoes&codigo=500&horas={horas}", motivo: null);

    [Then(@"^a evolução deve ter (\d+) horas, com (\d+) ocorrências e (\d+) coletas na hora corrente$")]
    public void EntaoEvolucao(int horas, long ocorrencias, long coletas)
    {
        Assert.Equal(200, Status);
        var itens = _corpo!["itens"]!.AsArray();
        Assert.Equal(horas, itens.Count);
        Assert.Equal(ocorrencias, itens[^1]!["ocorrencias"]!.GetValue<long>());
        Assert.Equal(coletas, itens[^1]!["coletas"]!.GetValue<long>());
        // As 7 de 2 horas atrás ficam na primeira hora, e a hora do meio, sem nenhuma, separa o problema de agora.
        Assert.Equal(7, itens[0]!["ocorrencias"]!.GetValue<long>());
        Assert.Equal(0, itens[1]!["ocorrencias"]!.GetValue<long>());
    }

    [Then(@"^o começo do problema deve ser a hora corrente, ainda acontecendo$")]
    public void EntaoComecoDoProblema()
    {
        var itens = _corpo!["itens"]!.AsArray();
        Assert.Equal(itens[^1]!["hora"]!.GetValue<string>(), _corpo!["inicioDoProblema"]!.GetValue<string>());
        Assert.False(_corpo!["comecouAntesDaJanela"]!.GetValue<bool>());
        Assert.True(_corpo!["aindaAcontecendo"]!.GetValue<bool>());
    }

    [Given(@"^fluxos ativos do Banco Estável com o último desfecho ""(.+)"", código ""(.+)"" e (\d+) e (\d+) falhas seguidas, e outro com ""sucesso""$")]
    public async Task DadoFluxosPeloDesfecho(string desfecho, string codigo, int falhas1, int falhas2)
    {
        await FluxoAsync("x-1", BancoEstavel, "c-1", "ativo", extras: new BsonDocument { ["ultimoDesfecho"] = desfecho, ["ultimoCodigoDeErro"] = codigo, ["falhasSeguidas"] = falhas1 });
        await FluxoAsync("x-2", BancoEstavel, "c-1", "ativo", extras: new BsonDocument { ["ultimoDesfecho"] = desfecho, ["ultimoCodigoDeErro"] = codigo, ["falhasSeguidas"] = falhas2 });
        await FluxoAsync("x-3", BancoEstavel, "c-1", "ativo", extras: new BsonDocument { ["ultimoDesfecho"] = "sucesso", ["ultimoCodigoDeErro"] = BsonNull.Value });
        await FluxoAsync("x-4", BancoEstavel, "c-1", "ativo", extras: new BsonDocument { ["ultimoDesfecho"] = "timeout", ["ultimoCodigoDeErro"] = "timeout" });
    }

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" com ""codigo"" ""(.+)"" e ""comFalha"" ""(.+)""$")]
    public Task QuandoListaPeloCodigo(string codigo, string comFalha) =>
        EnviarAsync(HttpMethod.Get, $"/api/v1/fluxos?codigo={codigo}&comFalha={comFalha}", motivo: null);

    [Then(@"^a resposta deve trazer só os dois fluxos com o código ""(.+)"", com (\d+) e (\d+) falhas para a quarentena$")]
    public void EntaoFluxosPeloCodigo(string codigo, int faltam1, int faltam2)
    {
        Assert.Equal(200, Status);
        var itens = _corpo!["itens"]!.AsArray();
        Assert.Equal(["x-1", "x-2"], itens.Select(Id));
        Assert.All(itens, i => Assert.Equal(codigo, i!["ultimoCodigoDeErro"]!.GetValue<string>()));
        Assert.Equal([faltam1, faltam2], itens.Select(i => i!["faltamParaQuarentena"]!.GetValue<int>()));
    }

    [Given(@"^fluxos do Banco Estável com a última falha há 10 minutos, há 1 minuto e sem falha guardada$")]
    public async Task DadoFluxosPelaUltimaFalha()
    {
        await FluxoAsync("u-dez", BancoEstavel, "c-1", "ativo", extras: new BsonDocument { ["ultimaFalhaEm"] = new BsonDateTime(DateTime.UtcNow.AddMinutes(-10)) });
        await FluxoAsync("u-um", BancoEstavel, "c-1", "ativo", extras: new BsonDocument { ["ultimaFalhaEm"] = new BsonDateTime(DateTime.UtcNow.AddMinutes(-1)) });
        await FluxoAsync("u-sem", BancoEstavel, "c-1", "ativo");
    }

    [When(@"^o BFF lista ""GET /api/v1/fluxos"" com ""ordem"" ""ultimaFalha"" de um em um$")]
    public async Task QuandoListaPelaUltimaFalha()
    {
        _paginasPelaFalha.Clear();
        string? cursor = null;
        do
        {
            await EnviarAsync(HttpMethod.Get, "/api/v1/fluxos?ordem=ultimaFalha&limite=1" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor)), motivo: null);
            Assert.Equal(200, Status);
            _paginasPelaFalha.AddRange(_corpo!["itens"]!.AsArray().Select(Id));
            cursor = _corpo!["proximoCursor"]?.GetValue<string>();
        }
        while (cursor is not null);
    }

    [Then(@"^as páginas devem trazer a falha de 1 minuto, a de 10 minutos e o fluxo sem falha, nessa ordem$")]
    public void EntaoPelaUltimaFalha() => Assert.Equal(["u-um", "u-dez", "u-sem"], _paginasPelaFalha);

    private readonly List<string> _paginasPelaFalha = [];

    [Given(@"^que o fluxo ""(.+)"" do Banco Estável guardou a última falha com 500 e o envelope de erro$")]
    public async Task DadoUltimaFalha(string id)
    {
        var em = DateTimeOffset.UtcNow.AddMinutes(-2);
        var falha = new UltimaFalha(em, "falha_transitoria", "500", new ChamadaQueFalhou(
            "GET",
            "/open-banking/accounts/v2/accounts/conta-mariana/transactions?fromBookingDate=2026-12-02&toBookingDate=2026-12-03&page-size=1000",
            Transacoes,
            500,
            false,
            "f0f0f0f0-0000-4000-8000-000000000001",
            null,
            "corr-da-falha",
            3,
            em,
            120,
            ["INTERNAL_ERROR"],
            """{"errors":[{"code":"INTERNAL_ERROR","title":"Erro interno","detail":"Falha simulada"}]}""",
            false,
            null));
        await ComClickHouseAsync();
        await FluxoAsync(id, BancoEstavel, "c-1", "ativo", extras: new BsonDocument
        {
            ["ultimoDesfecho"] = "falha_transitoria",
            ["ultimoCodigoDeErro"] = "500",
            ["falhasSeguidas"] = 2,
            ["ultimoCorrelationId"] = "corr-da-falha",
            ["ultimaFalhaEm"] = new BsonDateTime(em.UtcDateTime),
        });
        var fluxoId = id;
        ExecucaoRegistrada Linha(DateTimeOffset quando, string desfecho, string? codigo, ChamadaQueFalhou? chamada) =>
            new(quando, fluxoId, BancoEstavel, "contas", "transacoes", Transacoes, "c-1", "conta-1", desfecho, codigo, PoliticaDeDesfecho.ContaFalha(desfecho), chamada?.CorrelationId, chamada);
        await InserirExecucoesAsync([
            Linha(em.AddMinutes(-30), "falha_transitoria", "503", falha.Chamada! with { Status = 503, CorrelationId = "corr-antiga" }),
            Linha(em, falha.Desfecho, falha.Codigo, falha.Chamada),
            Linha(em.AddMinutes(1), "sucesso", null, null)]);
    }

    [When(@"^o BFF lê ""GET /api/v1/fluxos/falha"" do fluxo ""(.+)""$")]
    public Task QuandoLeAFalha(string id) => EnviarAsync(HttpMethod.Get, $"/api/v1/fluxos/falha?id={Uri.EscapeDataString(id)}", motivo: null);

    [Then(@"^a resposta deve trazer a URL, o status 500, o correlationId, o envelope de erro e a regra ""(.+)""$")]
    public void EntaoAFalha(string regra)
    {
        Assert.Equal(200, Status);
        Assert.Equal(3, _corpo!["faltamParaQuarentena"]!.GetValue<int>());
        var falha = _corpo!["ultimaFalha"]!;
        Assert.Equal(regra, falha["regra"]!.GetValue<string>());
        var chamada = falha["chamada"]!;
        Assert.StartsWith("/open-banking/accounts/v2/accounts/conta-mariana/transactions?", chamada["url"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(500, chamada["status"]!.GetValue<int>());
        Assert.Equal("corr-da-falha", chamada["correlationId"]!.GetValue<string>());
        Assert.Equal(["INTERNAL_ERROR"], chamada["errosOficiais"]!.AsArray().Select(e => e!.GetValue<string>()));
        Assert.Contains("Falha simulada", chamada["corpo"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    private sealed class MonitorFixo(OpcoesDoFiltroMqd valor) : IOptionsMonitor<OpcoesDoFiltroMqd>
    {
        public OpcoesDoFiltroMqd CurrentValue => valor;

        public OpcoesDoFiltroMqd Get(string? name) => valor;

        public IDisposable? OnChange(Action<OpcoesDoFiltroMqd, string?> listener) => null;
    }
}
