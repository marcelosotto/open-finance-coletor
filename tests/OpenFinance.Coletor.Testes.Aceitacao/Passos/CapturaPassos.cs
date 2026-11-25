using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Contrato.Serializacao;
using OpenFinance.Coletor.ProxyFalso;
using OpenFinance.Coletor.Testes.Compartilhado;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Passos de captura-de-trafego.feature (UC01, RN01 a RN09), pelo gateway de medição.</summary>
[Binding]
public sealed class CapturaPassos(ContextoDoGateway contexto)
{
    private const string Corpo = """{"data":[{"transactionId":"t-1"}],"links":{"self":"https://api.bancoestavel.exemplo/x"},"meta":{"totalRecords":1,"totalPages":1}}""";
    private static readonly ICatalogo Catalogo = CatalogoEmbutido.Carregar();
    private static readonly DateTimeOffset Dia = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

    private string _consentId = AmbienteDoGateway.Mariana;
    private string _fapiEnviado = string.Empty;
    private string _fapiRecebido = string.Empty;
    private string _token = string.Empty;
    private JsonElement _chamada;
    private JsonElement _resposta;
    private DateTimeOffset _inicio;
    private DateTimeOffset? _primeiroByte;

    // RN01
    [Given("^que a Instituição A chama (o Banco Estável|o Banco Alfa) em \"([^\"]*)\"$")]
    public Task DadoChama(string banco, string endpoint) =>
        contexto.ChamarAsync(ContextoDoGateway.ConsentimentoDe(banco), "GET", "/open-banking" + endpoint);

    [When("^a chamada termina$")]
    public async Task QuandoAChamadaTermina() => _chamada = (await contexto.NoPcmAsync())[0];

    [Then("^deve existir um evento \"chamada\\.capturada\" com o \"role\" \"([^\"]*)\"$")]
    public void EntaoComORole(string role) => Assert.Equal(role, _chamada.GetProperty("role").GetString());

    [Then("^\"clientOrgId\" e \"serverOrgId\" devem ser os \"organisationId\" de \"([^\"]*)\" e \"([^\"]*)\"$")]
    public void EntaoOrganizacoes(string cliente, string servidor)
    {
        Assert.Equal(ContextoDoGateway.OrganizacaoDe(cliente).ToString(), _chamada.GetProperty("clientOrgId").GetString());
        Assert.Equal(ContextoDoGateway.OrganizacaoDe(servidor).ToString(), _chamada.GetProperty("serverOrgId").GetString());
    }

    // RN02
    [Given("^que o app da Instituição A chama o Open Finance pelo gateway de medição$")]
    public Task DadoPeloGateway() => contexto.AmbienteAsync();

    [When("^a Instituição A faz (\\d+) chamadas GET com resposta 200 ao Banco Estável$")]
    public async Task QuandoFazChamadas(int quantidade)
    {
        for (var i = 1; i <= quantidade; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", $"/open-banking/accounts/v2/accounts?page={i}")).StatusCode);
        }
    }

    [Then("^o ingestor do Validador PCM deve receber (\\d+) eventos \"chamada\\.capturada\"$")]
    public async Task EntaoPcmRecebe(int quantidade)
    {
        var eventos = await contexto.NoPcmAsync(quantidade);
        Assert.Equal(quantidade, eventos.Count(e => e.GetProperty("eventType").GetString() == "chamada.capturada"));
    }

    [Then("^o ingestor do Validador MQD deve receber (\\d+) eventos \"resposta\\.capturada\"$")]
    public async Task EntaoMqdRecebe(int quantidade)
    {
        var eventos = await contexto.NoMqdAsync(quantidade);
        Assert.Equal(quantidade, eventos.Count(e => e.GetProperty("eventType").GetString() == "resposta.capturada"));
    }

    // RN03
    [Given("^que a Instituição A chama o Banco Estável em \"([^\"]*)\" com o \"x-fapi-interaction-id\" \"([^\"]*)\"$")]
    public void DadoChamaComFapi(string endpoint, string fapi)
    {
        _fapiEnviado = fapi;
        var rota = "/open-banking" + endpoint.Replace("{accountId}", "acc-1", StringComparison.Ordinal) + "?fromBookingDate=2026-11-01&page=1";
        contexto.ChamadaPendente = async () =>
        {
            await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", rota, ajustar: p => p.Headers.TryAddWithoutValidation("x-fapi-interaction-id", _fapiEnviado));
            _chamada = (await contexto.NoPcmAsync())[0];
            _resposta = (await contexto.NoMqdAsync())[0];
        };
    }

    [Given("^o Banco Estável responde 200 com o \"x-fapi-interaction-id\" \"([^\"]*)\"$")]
    public async Task DadoRespondeComFapi(string fapi)
    {
        _fapiRecebido = fapi;
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar(
            [new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json", ["x-fapi-interaction-id"] = fapi }, Corpo = Corpo }]);
    }

    [When("^o registro chega ao Coletor$")]
    public async Task QuandoORegistroChega()
    {
        if (contexto.RegistroDeDominio is not null)
        {
            MontarDoRegistro(contexto);
            _chamada = contexto.EventoDoDominio!.Value;
            return;
        }

        await contexto.ExecutarPendenteAsync();
    }

    [Then("^ele deve trazer método, URL, status, instantes de envio e de fim em UTC com milissegundos, tamanho, query string e \"consentId\"$")]
    public void EntaoDadosDaChamada()
    {
        Assert.Equal("GET", _chamada.GetProperty("httpMethod").GetString());
        Assert.Equal("/open-banking/accounts/v2/accounts/acc-1/transactions", _chamada.GetProperty("path").GetString());
        Assert.Equal(200, _chamada.GetProperty("statusCode").GetInt32());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", _chamada.GetProperty("timestamp").GetString());
        Assert.True(_chamada.GetProperty("processTimespan").GetInt64() >= 1);
        Assert.Equal(Encoding.UTF8.GetByteCount(Corpo), _chamada.GetProperty("responseBytes").GetInt64());
        Assert.Equal("fromBookingDate=2026-11-01&page=1", _resposta.GetProperty("query").GetString());
        Assert.Equal(AmbienteDoGateway.Mariana, _resposta.GetProperty("consentId").GetString());
        Assert.Equal(AmbienteDoGateway.Mariana, _chamada.GetProperty("additionalInfo").GetProperty("consentId").GetString());
    }

    [Then("^deve trazer o \"x-fapi-interaction-id\" enviado e o recebido$")]
    public void EntaoFapis()
    {
        Assert.Equal(_fapiEnviado, _chamada.GetProperty("fapiInteractionId").GetString());
        Assert.Equal(_fapiRecebido, _chamada.GetProperty("receivedFapiInteractionId").GetString());
    }

    // RN02 — repasse sem mudança
    [Given("^que o app da Instituição A chama o gateway em \"/\\{consentId\\}(/[^\"]*)\" com um token$")]
    public void DadoChamaOGateway(string rota) =>
        contexto.ChamadaPendente = () => contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", rota, ajustar: p => p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "token-de-teste"));

    [When("^o proxy do fornecedor responde 200 com um corpo$")]
    public async Task QuandoOProxyResponde()
    {
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar(
            [new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json", ["x-v"] = "2.0.0", ["x-fapi-interaction-id"] = "0b5e7f3e-1c2d-4e5f-8a9b-0c1d2e3f4a5b" }, Corpo = Corpo }]);
        await contexto.ExecutarPendenteAsync();
    }

    [Then("^o app deve receber o mesmo status, os mesmos cabeçalhos e o mesmo corpo$")]
    public void EntaoMesmaResposta()
    {
        Assert.Equal(HttpStatusCode.OK, contexto.Resposta!.StatusCode);
        Assert.Equal("2.0.0", contexto.Resposta.Headers.GetValues("x-v").Single());
        Assert.Equal("0b5e7f3e-1c2d-4e5f-8a9b-0c1d2e3f4a5b", contexto.Resposta.Headers.GetValues("x-fapi-interaction-id").Single());
        Assert.Equal("application/json", contexto.Resposta.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Corpo, Encoding.UTF8.GetString(contexto.CorpoDaResposta));
    }

    [Then("^o proxy deve ter recebido o mesmo token, a mesma rota e o mesmo consentimento$")]
    public void EntaoProxyRecebeuIgual()
    {
        var recebido = Assert.Single(contexto.Ambiente!.Proxy.Estado.Recebidos());
        Assert.Equal("Bearer token-de-teste", recebido.Cabecalhos["Authorization"]);
        Assert.Equal("/open-banking/accounts/v2/accounts", recebido.Rota);
        Assert.Equal(AmbienteDoGateway.Mariana, recebido.ConsentId);
    }

    // RN03a
    [Given("^que o consentimento \"([^\"]*)\" é de Mariana no Banco Estável$")]
    public void DadoConsentimentoDeMariana(string consentId)
    {
        _consentId = consentId;
        contexto.UsarConsentimentos(ContextoDoGateway.Consentimento(consentId, ContextoDoGateway.BancoEstavel, "900.123.456-78"));
    }

    [When("^o app chama o gateway com o consentimento \"([^\"]*)\"$")]
    public async Task QuandoChamaComConsentimento(string consentId)
    {
        await contexto.ChamarAsync(consentId, "GET", "/open-banking/accounts/v2/accounts");
        _chamada = (await contexto.NoPcmAsync())[0];
    }

    [Then("^o evento \"chamada\\.capturada\" deve trazer o \"serverOrgId\" do Banco Estável e o \"documentHash\" de Mariana$")]
    public void EntaoBancoEDocumento()
    {
        Assert.Equal(ContextoDoGateway.BancoEstavel.ToString(), _chamada.GetProperty("serverOrgId").GetString());
        Assert.Equal(Hmac.DoDocumento("900.123.456-78"), _chamada.GetProperty("documentHash").GetString());
        Assert.Equal(_consentId, _chamada.GetProperty("additionalInfo").GetProperty("consentId").GetString());
    }

    // RN03a, RN66
    [Given("^que o consentimento \"([^\"]*)\" não está no registro de consentimentos$")]
    public void DadoConsentimentoDesconhecido(string consentId) => _consentId = consentId;

    [When("^o app chama o gateway com esse consentimento$")]
    public async Task QuandoChamaComEsseConsentimento()
    {
        await contexto.ChamarAsync(_consentId, "GET", "/open-banking/accounts/v2/accounts");
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => contexto.Ambiente!.Logs.Registros.Any(r => r.Mensagem.Contains("contexto_incompleto", StringComparison.Ordinal))));
    }

    [Then("^a chamada deve ser repassada e respondida normalmente$")]
    public void EntaoRespondidaNormalmente()
    {
        Assert.Equal(HttpStatusCode.OK, contexto.Resposta!.StatusCode);
        Assert.Equal(_consentId, Assert.Single(contexto.Ambiente!.Proxy.Estado.Recebidos()).ConsentId);
    }

    [Then("^nenhum evento deve sair$")]
    public async Task EntaoNenhumEvento()
    {
        await Task.Delay(500);
        Assert.Empty(contexto.Ambiente!.Pcm.Estado.Recebidos());
        Assert.Empty(contexto.Ambiente.Mqd.Estado.Recebidos());
    }

    // RN04
    [Given("^que a Instituição A chama \"(/open-banking/[^\"]*)\"$")]
    public void DadoChamaUrl(string rota) => contexto.ChamadaPendente = async () =>
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", rota);
        _chamada = (await contexto.NoPcmAsync())[0];
    };

    [Then("^o evento \"chamada\\.capturada\" deve sair com o endpoint vazio e \"unknownEndpoint\" verdadeiro$")]
    public void EntaoForaDoCatalogo()
    {
        Assert.Equal(string.Empty, _chamada.GetProperty("endpoint").GetString());
        Assert.True(_chamada.GetProperty("unknownEndpoint").GetBoolean());
    }

    // RN05, PR04
    [Given("^que a medição falha ao montar o evento de uma chamada$")]
    public void DadoMedicaoFalha() => contexto.Servicos.Add(s =>
    {
        s.RemoveAll<IRegistroDeConsentimentos>();
        s.AddSingleton<IRegistroDeConsentimentos>(new RegistroQueLanca());
    });

    [When("^o app chama o gateway$")]
    public Task QuandoOAppChama() => contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts");

    [Then("^o app deve receber a resposta do proxy normalmente$")]
    public void EntaoRespostaNormal()
    {
        Assert.Equal(HttpStatusCode.OK, contexto.Resposta!.StatusCode);
        Assert.Contains(AmbienteDoGateway.Mariana, Encoding.UTF8.GetString(contexto.CorpoDaResposta), StringComparison.Ordinal);
    }

    [Then("^a falha deve virar log e métrica$")]
    public async Task EntaoLogEMetrica()
    {
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => contexto.Ambiente!.Logs.Registros.Any(r => r.Evento == "Gateway.FalhaNaMedicao")));
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => Medidas().Soma("coletor.gateway.falhas_na_medicao") >= 1));
    }

    // RN73
    [Given("^que o app chama o gateway com \"Authorization: Bearer ([^\"]*)\"$")]
    public async Task DadoChamaComToken(string token)
    {
        _token = token;
        contexto.OuvirTraces();
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts", ajustar: p => p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token));
    }

    [Then("^o proxy deve ter recebido o token$")]
    public void EntaoProxyRecebeuOToken() =>
        Assert.Equal("Bearer " + _token, Assert.Single(contexto.Ambiente!.Proxy.Estado.Recebidos()).Cabecalhos["Authorization"]);

    [Then("^o token não deve aparecer em evento, log, trace nem buffer$")]
    public async Task EntaoTokenNaoAparece()
    {
        await contexto.NoMqdAsync();
        Assert.DoesNotContain(contexto.Saidas(comCorpoDoMqd: true), s => s.Contains(_token, StringComparison.Ordinal));
    }

    // RN05
    [Given("^que o ingestor do Validador MQD está fora do ar$")]
    public void DadoMqdFora() => contexto.MqdFora = true;

    [When("^a Instituição A faz chamadas ao Banco Estável$")]
    public async Task QuandoFazChamadasAoEstavel()
    {
        for (var i = 0; i < 5; i++)
        {
            await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts");
        }
    }

    [Then("^o ingestor do Validador PCM deve continuar recebendo os eventos$")]
    public async Task EntaoPcmContinua() => Assert.Equal(5, (await contexto.NoPcmAsync(5)).Count);

    // RN05 — fila do envio cheia
    [Given("^que a fila do Coletor para o Validador PCM está cheia$")]
    public async Task DadoFilaCheia()
    {
        contexto.Configuracao["Coletor:Envio:LimiteDaFila"] = "1";
        contexto.Configuracao["Coletor:Envio:Destinos:ValidadorPcm:Url"] = "http://127.0.0.1:1";
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "POST", "/open-banking/consents/v3/consents", new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => Medidas().Soma("coletor.envio.tentativas") >= 1));
    }

    [When("^chega um novo registro de captura$")]
    public async Task QuandoChegaNovoRegistro()
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "POST", "/open-banking/consents/v3/consents", new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => Medidas().Soma("coletor.envio.descartes", ("motivo", "fila_cheia")) >= 1));
    }

    [Then("^o registro mais novo deve ser descartado$")]
    public async Task EntaoMaisNovoDescartado()
    {
        // O primeiro evento continua no buffer, esperando o Validador PCM voltar; o novo não entrou.
        var buffer = contexto.Ambiente!.Servicos.GetRequiredService<OpenFinance.Coletor.Captura.Envio.IBufferDeEnvio>();
        Assert.Equal(1, await buffer.TamanhoAsync(OpenFinance.Coletor.Captura.Envio.Destino.ValidadorPcm, CancellationToken.None));
    }

    // RN06
    [Given("^que a chamada com \"role\" \"([^\"]*)\" começou às (\\d\\d:\\d\\d:\\d\\d\\.\\d{3})$")]
    public void DadoComecou(string role, string instante)
    {
        Assert.Equal("CLIENT", role);
        _inicio = Instante(instante);
    }

    [Given("^o primeiro byte da resposta passou às (\\d\\d:\\d\\d:\\d\\d\\.\\d{3})$")]
    public void DadoPrimeiroByte(string instante) => _primeiroByte = Instante(instante);

    [Given("^o último byte da resposta passou às (\\d\\d:\\d\\d:\\d\\d\\.\\d{3})$")]
    public void DadoUltimoByte(string instante) =>
        contexto.RegistroDeDominio = Registro(DesfechoDoRepasse.Resposta, 200, _inicio, _primeiroByte, Instante(instante));

    [Then("^\"timestamp\" deve ser (\\d\\d:\\d\\d:\\d\\d\\.\\d{3})$")]
    public void EntaoTimestamp(string instante) =>
        Assert.Equal(Instante(instante), contexto.EventoDoDominio!.Value.GetProperty("timestamp").GetDateTimeOffset());

    [Then("^\"processTimespan\" deve ser (\\d+)$")]
    public void EntaoProcessTimespan(long valor) => Assert.Equal(valor, contexto.EventoDoDominio!.Value.GetProperty("processTimespan").GetInt64());

    [Then("^\"timeToFirstByte\" deve ser (\\d+)$")]
    public void EntaoTimeToFirstByte(long valor) => Assert.Equal(valor, contexto.EventoDoDominio!.Value.GetProperty("timeToFirstByte").GetInt64());

    // RN06 — timeout
    [Given("^que a chamada da Instituição A ao Banco Lento não recebeu resposta em 15 segundos$")]
    public void DadoSemResposta()
    {
        _inicio = Dia.AddHours(10);
        contexto.RegistroDeDominio = Registro(DesfechoDoRepasse.Timeout, null, _inicio, null, _inicio.AddSeconds(15));
    }

    [Then("^\"statusCode\" deve ser (\\d+)$")]
    public void EntaoStatus(int status) => Assert.Equal(status, contexto.EventoDoDominio!.Value.GetProperty("statusCode").GetInt32());

    [Then("^\"processTimespan\" deve ser o tempo esperado$")]
    public void EntaoTempoEsperado() => Assert.Equal(15_000, contexto.EventoDoDominio!.Value.GetProperty("processTimespan").GetInt64());

    [Then("^\"timeToFirstByte\" deve ficar vazio$")]
    public void EntaoSemPrimeiroByte() => Assert.Equal(JsonValueKind.Null, contexto.EventoDoDominio!.Value.GetProperty("timeToFirstByte").ValueKind);

    // RN06a
    [Given("^que a chamada da Instituição A ao Banco Lento termina em \"([^\"]*)\"$")]
    public void DadoTerminaEm(string falha)
    {
        _inicio = Dia.AddHours(10);
        contexto.RegistroDeDominio = falha switch
        {
            "15 s sem resposta" => Registro(DesfechoDoRepasse.Timeout, null, _inicio, null, _inicio.AddSeconds(15)),
            "conexão recusada" => Registro(DesfechoDoRepasse.FalhaDeConexao, null, _inicio, null, _inicio.AddMilliseconds(2)),
            "cancelada antes de ser enviada" => Registro(DesfechoDoRepasse.CanceladaAntesDoEnvio, null, _inicio, null, _inicio),
            _ => throw new ArgumentException(falha, nameof(falha)),
        };
    }

    [Then("^o evento \"chamada\\.capturada\" deve ter o \"outcome\" \"([^\"]*)\" e o \"statusCode\" (\\d+|vazio)$")]
    public void EntaoOutcomeEStatus(string outcome, string status)
    {
        Assert.Equal(outcome, _chamada.GetProperty("outcome").GetString());
        if (status == "vazio")
        {
            Assert.Equal(JsonValueKind.Null, _chamada.GetProperty("statusCode").ValueKind);
        }
        else
        {
            Assert.Equal(int.Parse(status, CultureInfo.InvariantCulture), _chamada.GetProperty("statusCode").GetInt32());
        }
    }

    // RN07
    [Given("^que o Banco Estável devolve um \"x-fapi-interaction-id\" diferente do enviado$")]
    public void DadoFapiDiferente()
    {
        _fapiEnviado = "d6f4b5e2-6a3f-4c4d-9a51-1f0a2a6b7c8d";
        _fapiRecebido = "0b5e7f3e-1c2d-4e5f-8a9b-0c1d2e3f4a5b";
    }

    [Given("^um corpo fora do schema$")]
    public async Task DadoCorpoForaDoSchema() =>
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar(
            [new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json", ["x-fapi-interaction-id"] = _fapiRecebido }, Corpo = """{"dados":"fora do schema","total":-1}""" }]);

    [When("^o Coletor registra a chamada$")]
    public async Task QuandoRegistra()
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts", ajustar: p => p.Headers.TryAddWithoutValidation("x-fapi-interaction-id", _fapiEnviado));
        _chamada = (await contexto.NoPcmAsync())[0];
        _resposta = (await contexto.NoMqdAsync())[0];
    }

    [Then("^os dois valores e o corpo devem sair como vieram$")]
    public void EntaoComoVieram()
    {
        Assert.Equal(_fapiEnviado, _chamada.GetProperty("fapiInteractionId").GetString());
        Assert.Equal(_fapiRecebido, _chamada.GetProperty("receivedFapiInteractionId").GetString());
        Assert.Equal(_fapiRecebido, _resposta.GetProperty("receivedFapiInteractionId").GetString());
        Assert.Equal("fora do schema", _resposta.GetProperty("body").GetProperty("dados").GetString());
        Assert.Equal(-1, _resposta.GetProperty("body").GetProperty("total").GetInt32());
    }

    [Then("^nenhum erro deve ser atribuído pelo Coletor$")]
    public void EntaoSemErro()
    {
        Assert.Equal("response", _chamada.GetProperty("outcome").GetString());
        Assert.Equal(200, _chamada.GetProperty("statusCode").GetInt32());
        Assert.False(_chamada.GetProperty("additionalInfo").TryGetProperty("errorCodes", out _));
    }

    // RN08
    [When("^a Instituição A chama \"(GET|POST) ([^\"]*)\" no Banco Estável$")]
    public async Task QuandoChamaApi(string metodo, string caminho)
    {
        var rota = caminho == "/token" ? caminho : "/open-banking" + caminho;
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, metodo, rota, metodo == "POST" ? new StringContent("{}", Encoding.UTF8, "application/json") : null);
        _chamada = (await contexto.NoPcmAsync())[0];
        Assert.Equal(rota, _chamada.GetProperty("path").GetString());
    }

    [Then("^deve existir um evento \"chamada\\.capturada\"$")]
    public void EntaoExisteChamada() => Assert.Equal("chamada.capturada", _chamada.GetProperty("eventType").GetString());

    // RN09
    [Given("^que a implantação tem a marca \"([^\"]*)\"$")]
    public void DadoMarca(string marca) => contexto.Configuracao["Coletor:Envio:Ambiente"] = marca;

    [When("^o Coletor emite um evento$")]
    public async Task QuandoEmiteUmEvento()
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/resources/v3/resources");
        _chamada = (await contexto.NoPcmAsync())[0];
    }

    [Then("^o campo \"environment\" deve ser \"([^\"]*)\"$")]
    public void EntaoEnvironment(string marca) => Assert.Equal(marca, _chamada.GetProperty("environment").GetString());

    /// <summary>Monta o evento do registro do cenário pelo montador do processo (RN06, RN06a).</summary>
    internal static void MontarDoRegistro(ContextoDoGateway contexto)
    {
        var registro = contexto.RegistroDeDominio!;
        var consentimento = new ConsentimentoResolvido(registro.ConsentId, ContextoDoGateway.BancoEstavel, "https://api.bancolento.exemplo", null, null, new Dictionary<string, string>());
        var eventos = MontadorDeEventos.Montar(
            registro,
            consentimento,
            Catalogo.Identificar(registro.Metodo, registro.Rota),
            new OpcoesDoFiltroMqd(),
            new OrigemDosEventos(AmbienteDoGateway.Instituicao, AmbienteDoGateway.Software, Exemplos.Ambiente, Exemplos.Produtor, 4 * 1024 * 1024),
            registro.Fim);
        contexto.EventoDoDominio = JsonDocument.Parse(SerializadorDeEventos.ParaJson(eventos[0])).RootElement.Clone();
    }

    private static RegistroDeCaptura Registro(DesfechoDoRepasse desfecho, int? status, DateTimeOffset inicio, DateTimeOffset? primeiro, DateTimeOffset fim) => new()
    {
        CaptureId = Guid.NewGuid(),
        ConsentId = "c-lento",
        Metodo = "GET",
        Rota = "/open-banking/accounts/v2/accounts",
        Timestamp = inicio,
        PrimeiroByte = primeiro,
        Fim = fim,
        Desfecho = desfecho,
        Status = status,
    };

    private static DateTimeOffset Instante(string hora) =>
        Dia + TimeSpan.ParseExact(hora, @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);

    private Medidas Medidas() => contexto.Medidas();

    private sealed class RegistroQueLanca : IRegistroDeConsentimentos
    {
        public ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("falha provocada pelo cenário");
    }
}

/// <summary>O HMAC-SHA256 esperado, calculado aqui com a chave falsa, sem usar o componente do Coletor.</summary>
internal static class Hmac
{
    private static readonly byte[] Chave = Convert.FromBase64String(AmbienteDoGateway.ChaveFalsa);

    public static string DoTexto(string texto, byte[]? chave = null) =>
        Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(chave ?? Chave, Encoding.UTF8.GetBytes(texto)));

    public static string DoDocumento(string documento, byte[]? chave = null) =>
        DoTexto(new string([.. documento.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant)]), chave);
}
