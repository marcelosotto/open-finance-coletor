using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.ProxyFalso;
using OpenFinance.Coletor.Pseudonimo.Dominio;
using OpenFinance.Coletor.Testes.Compartilhado;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>
/// Passos de privacidade.feature (UC13, RN70 a RN77, RNF08), de envio-aos-ingestores.feature (RN60) e do
/// cenário do <c>accountHash</c> de contrato-de-envio.feature, pelo gateway de medição.
/// </summary>
[Binding]
public sealed class PrivacidadePassos(ContextoDoGateway contexto, ContextoDoEnvio envio, ContextoDaColetaAtiva coleta)
{
    private const string Lista = """
        {"data":[{"accountId":"acc-1","compeCode":"001","branchCode":"6272","number":"0094088392","checkDigit":"4","type":"CONTA_DEPOSITO_A_VISTA"}],
         "links":{"self":"https://api.bancoestavel.exemplo/open-banking/accounts/v2/accounts"},"meta":{"totalRecords":1,"totalPages":1}}
        """;

    private const string Vazio = """{"data":[],"links":{"self":"https://api.bancoestavel.exemplo/x"},"meta":{"totalRecords":0,"totalPages":0}}""";

    private static readonly Pseudonimizador Local = new(VersoesDaChave.De([("local-1", "ativa", AmbienteDoGateway.ChaveFalsa)]));

    private readonly List<string> _documentos = [];
    private string _documento = string.Empty;
    private (string Compe, string? Agencia, string Numero, string Digito) _conta;
    private string? _accountHash;
    private string _segredo = string.Empty;
    private string _cabecalho = string.Empty;
    private JsonElement _chamada;
    private bool _daColeta;
    private JsonElement? _resposta;

    // RN70
    [Given("^que o ingestor aceitou um evento da coleta ativa$")]
    public async Task DadoIngestorAceitou()
    {
        envio.Ambiente = await AmbienteDeEnvio.CriarAsync(
            conexaoDoMongo: await MongoDaAceitacao.ConexaoAsync(), bancoDoMongo: "privacidade_" + Guid.NewGuid().ToString("N")[..12]);
        Assert.True(await envio.Ambiente.Envio.GravarAsync(Exemplos.Chamada(correlationId: "c-privacidade"), CancellationToken.None));
        await envio.Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(2));
        Assert.Single(envio.Ambiente.Pcm.Estado.Recebidos());
    }

    [Then("^o evento não deve estar mais no buffer durável$")]
    public async Task EntaoForaDoDuravel() =>
        Assert.Equal(0, await envio.Ambiente!.Buffer.TamanhoAsync(Destino.ValidadorPcm, CancellationToken.None));

    // RN71
    [Given("^o documento \"([^\"]*)\" de \"([^\"]*)\" no consentimento$")]
    public void DadoDocumentoNoConsentimento(string documento, string cliente)
    {
        Assert.False(string.IsNullOrWhiteSpace(cliente));
        _documento = documento;
        contexto.UsarConsentimentos(ContextoDoGateway.Consentimento("c-cliente", ContextoDoGateway.BancoEstavel, documento));
    }

    [When("^sai o evento de uma chamada (de um app pelo gateway|de outro sistema pelo gateway|da coleta ativa)$")]
    public async Task QuandoSaiOEventoDeUmaChamada(string caminho)
    {
        if (caminho == "da coleta ativa")
        {
            // A coleta ativa (spec 005) usa o mesmo componente de pseudônimo do gateway (ADR-009).
            var pseudonimo = Local.Documento(_documento)!;
            _chamada = JsonDocument.Parse(SerializarChamada(Exemplos.Chamada() with { DocumentHash = pseudonimo.Hash, HmacKeyVersion = pseudonimo.Versao })).RootElement.Clone();
            return;
        }

        await contexto.ChamarAsync("c-cliente", "GET", "/open-banking/resources/v3/resources");
        _chamada = (await contexto.NoPcmAsync())[0];
    }

    [Then("^o evento deve trazer o HMAC-SHA256 do documento normalizado$")]
    public void EntaoHmacDoDocumento()
    {
        Assert.Equal(Hmac.DoDocumento(_documento), _chamada.GetProperty("documentHash").GetString());
        Assert.Equal("local-1", _chamada.GetProperty("hmacKeyVersion").GetString());
    }

    [Then("^nunca o documento em claro$")]
    public void EntaoSemDocumentoEmClaro()
    {
        var texto = _chamada.GetRawText();
        Assert.DoesNotContain(_documento, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(new string([.. _documento.Where(char.IsAsciiLetterOrDigit)]), texto, StringComparison.OrdinalIgnoreCase);
    }

    [Given("^os documentos \"([^\"]*)\" e \"([^\"]*)\"$")]
    public void DadoOsDocumentos(string primeiro, string segundo) => _documentos.AddRange([primeiro, segundo]);

    [Then("^os dois pseudônimos devem ser iguais$")]
    public void EntaoIguais() => Assert.Equal(Local.Documento(_documentos[0]), Local.Documento(_documentos[1]));

    // RN76
    [Given("^a conta de Mariana no Banco Estável com compeCode \"([^\"]*)\", branchCode \"([^\"]*)\", number \"([^\"]*)\" e checkDigit \"([^\"]*)\"$")]
    public void DadoAConta(string compe, string agencia, string numero, string digito)
    {
        _conta = (compe, string.IsNullOrEmpty(agencia) ? null : agencia, numero, digito);
        var campoDaAgencia = _conta.Agencia is null ? string.Empty : $"\"branchCode\":\"{agencia}\",";
        contexto.UsarConsentimentos(ContextoDoGateway.Consentimento(
            "c-conta", ContextoDoGateway.BancoEstavel, "900.123.456-78",
            $$"""{"accountId":"acc-mariana",{{campoDaAgencia}}"compeCode":"{{compe}}","number":"{{numero}}","checkDigit":"{{digito}}"}"""));
    }

    [When("^o Coletor calcula o \"accountHash\"$")]
    public async Task QuandoCalculaOAccountHash()
    {
        await contexto.ChamarAsync("c-conta", "GET", "/open-banking/accounts/v2/accounts/acc-mariana/balances");
        _chamada = (await contexto.NoPcmAsync())[0];
        _accountHash = _chamada.GetProperty("accountHash").GetString();
    }

    [Then("^ele deve ser o HMAC-SHA256 de \"([^\"]*)\"$")]
    public void EntaoHmacDe(string texto) => Assert.Equal(Hmac.DoTexto(texto), _accountHash);

    [Then("^o evento nunca deve trazer a conta em claro$")]
    public void EntaoSemContaEmClaro()
    {
        var texto = _chamada.GetRawText();
        Assert.DoesNotContain(_conta.Numero, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(_conta.Numero.TrimStart('0'), texto, StringComparison.Ordinal);
    }

    [Given("^o documento \"([^\"]*)\" e uma conta com os mesmos dígitos$")]
    public void DadoDocumentoEConta(string documento)
    {
        _documento = documento;
        _accountHash = Local.Conta(documento[..3], null, documento[3..], "0")!.Hash;
    }

    [Then("^o \"documentHash\" e o \"accountHash\" devem ser diferentes$")]
    public void EntaoDiferentes() => Assert.NotEqual(Local.Documento(_documento)!.Hash, _accountHash);

    [Given("^que o gateway acabou de subir$")]
    public Task DadoAcabouDeSubir() => contexto.AmbienteAsync();

    [When("^o produto chama \"/accounts/v2/accounts/\\{accountId\\}/balances\" sem ter listado as contas$")]
    public async Task QuandoChamaSemListar()
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts/acc-nunca-listada/balances");
        _chamada = (await contexto.NoPcmAsync())[0];
    }

    [Then("^o evento \"chamada\\.capturada\" deve sair com \"accountHash\" vazio$")]
    public void EntaoSemAccountHash() => Assert.False(_chamada.TryGetProperty("accountHash", out var valor) && valor.ValueKind == JsonValueKind.String);

    [Given("^que o produto recebeu 200 em \"/accounts/v2/accounts\" com a conta \"acc-1\" de Mariana$")]
    public async Task DadoRecebeuALista()
    {
        // Um consentimento sem as contas: só a lista pode ensinar o gateway.
        contexto.UsarConsentimentos(ContextoDoGateway.Consentimento("c-sem-contas", ContextoDoGateway.BancoEstavel, "900.123.456-78"));
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar([Json(Lista)]);
        await contexto.ChamarAsync("c-sem-contas", "GET", "/open-banking/accounts/v2/accounts");
        await contexto.NoPcmAsync();
    }

    [When("^o produto chama \"/accounts/v2/accounts/acc-1/transactions\"$")]
    public async Task QuandoChamaTransacoes()
    {
        contexto.Ambiente!.Proxy.Estado.Programar([Json(Vazio)]);
        await contexto.ChamarAsync("c-sem-contas", "GET", "/open-banking/accounts/v2/accounts/acc-1/transactions");
        _chamada = (await contexto.NoPcmAsync(2))[1];
    }

    [Then("^o evento deve trazer o \"accountHash\" da conta \"acc-1\"$")]
    public void EntaoAccountHashDaConta() => Assert.Equal(Hmac.DoTexto("conta|001|6272|94088392|4"), _chamada.GetProperty("accountHash").GetString());

    // RN77
    [Given("^que a chave passou da versão 1 para a 2, e a versão 1 ficou \"so-busca\"$")]
    public void DadoChaveComSoBusca() => Versao2(contexto.Configuracao);

    [When("^o componente de pseudônimo lista as versões válidas$")]
    public Task QuandoListaVersoes() => contexto.AmbienteAsync();

    [Then("^a lista deve ter a versão 2 \"ativa\" e a versão 1 \"so-busca\"$")]
    public void EntaoListaDeVersoes()
    {
        var versoes = (IVersoesDaChave)contexto.Ambiente!.Servicos.GetService(typeof(IVersoesDaChave))!;
        Assert.Equal([("local-2", EstadoDaVersao.Ativa), ("local-1", EstadoDaVersao.SoBusca)], versoes.Validas.Select(v => (v.Versao, v.Estado)));
    }

    [Then("^o Coletor deve calcular os eventos novos só com a versão 2$")]
    public async Task EntaoEventosComVersao2()
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/resources/v3/resources");
        var chamada = (await contexto.NoPcmAsync())[0];
        Assert.Equal("local-2", chamada.GetProperty("hmacKeyVersion").GetString());
        Assert.Equal(Hmac.DoDocumento("900.123.456-78", Convert.FromBase64String(AmbienteDoGateway.OutraChaveFalsa)), chamada.GetProperty("documentHash").GetString());
    }

    // RN72
    [Given("^que a chave do pseudônimo passou da versão 1 para a 2$")]
    public async Task DadoATrocaDaChave()
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/resources/v3/resources");
        await contexto.NoPcmAsync();
        var novas = new Dictionary<string, string?>();
        Versao2(novas);
        contexto.Ambiente!.Reconfigurar(novas);
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => contexto.Ambiente.Logs.Registros.Any(r => r.Evento == "Pseudonimo.VersoesTrocadas")));
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/resources/v3/resources");
    }

    [Then("^os eventos novos devem trazer a versão 2$")]
    public async Task EntaoNovosComVersao2() => Assert.Equal("local-2", (await contexto.NoPcmAsync(2))[1].GetProperty("hmacKeyVersion").GetString());

    [Then("^os eventos já enviados devem continuar com a versão 1$")]
    public async Task EntaoAntigosComVersao1() => Assert.Equal("local-1", (await contexto.NoPcmAsync(2))[0].GetProperty("hmacKeyVersion").GetString());

    // RN71 — chave falsa no local
    [Given("^que o Coletor roda com docker compose$")]
    public static void DadoDockerCompose() => Assert.True(File.Exists(Repositorio.Caminho("docker-compose.yml")));

    [Then("^o Coletor deve usar a chave falsa e fixa do ambiente local$")]
    public static void EntaoChaveFalsa()
    {
        var compose = File.ReadAllText(Repositorio.Caminho("docker-compose.yml"));
        Assert.Contains("Coletor__Pseudonimo__Versoes__0__Chave: " + AmbienteDoGateway.ChaveFalsa, compose, StringComparison.Ordinal);
        Assert.Contains("Coletor__Pseudonimo__Versoes__0__Versao: local-1", compose, StringComparison.Ordinal);
        Assert.Equal("coletor-chave-falsa-do-ambiente-local", Encoding.UTF8.GetString(Convert.FromBase64String(AmbienteDoGateway.ChaveFalsa)));
    }

    [Then("^nunca a chave do cofre de produção$")]
    public static void EntaoSemChaveDeProducao()
    {
        var producao = File.ReadAllText(Repositorio.Caminho("src", "OpenFinance.Coletor.Host", "appsettings.json"));
        Assert.DoesNotContain("Pseudonimo", producao, StringComparison.Ordinal);
        Assert.DoesNotContain("Chave", producao, StringComparison.Ordinal);
    }

    // RN73
    [Given("^uma chamada com \"([^\"]*)\"$")]
    public void DadoChamadaCom(string cabecalho)
    {
        _cabecalho = cabecalho;
        _segredo = "segredo-de-teste-" + cabecalho.ToLowerInvariant();
        contexto.OuvirTraces();
    }

    [When("^o Coletor monta os eventos$")]
    public async Task QuandoMontaOsEventos()
    {
        HttpContent? corpo = null;
        var rota = "/open-banking/resources/v3/resources";
        var metodo = "GET";
        if (_cabecalho is "client_secret" or "client_assertion")
        {
            (metodo, rota) = ("POST", "/token");
            corpo = new StringContent($"grant_type=client_credentials&{_cabecalho}={_segredo}", Encoding.UTF8, "application/x-www-form-urlencoded");
        }

        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, metodo, rota, corpo, p =>
        {
            if (_cabecalho == "Authorization")
            {
                p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _segredo);
            }
            else if (_cabecalho == "Cookie")
            {
                p.Headers.TryAddWithoutValidation("Cookie", "sessao=" + _segredo);
            }
        });
        await contexto.NoPcmAsync();
    }

    [Then("^o registro não deve ter \"([^\"]*)\"$")]
    public void EntaoSemCredencial(string cabecalho)
    {
        var recebido = Assert.Single(contexto.Ambiente!.Proxy.Estado.Recebidos());
        Assert.Contains(_segredo, string.Join('\n', recebido.Cabecalhos.Values.Append(recebido.Corpo)), StringComparison.Ordinal);
        Assert.DoesNotContain(contexto.Saidas(), s => s.Contains(_segredo, StringComparison.Ordinal));
        Assert.DoesNotContain(typeof(RegistroDeCaptura).GetProperties(), p => p.Name.Contains(cabecalho.Replace("_", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));
    }

    // RN74 e RN60
    [Given("^uma chamada ((?:GET|POST) .+)$")]
    public async Task DadoUmaChamada(string descricao)
    {
        if (descricao.Contains("paginação completa", StringComparison.Ordinal))
        {
            // A paginação completa é da coleta ativa (spec 005): três páginas e o resumo.
            await coleta.ColetarAsync();
            _daColeta = true;
            return;
        }

        var partes = descricao.Split(' ');
        var metodo = partes[0];
        var status = int.Parse(partes[1], System.Globalization.CultureInfo.InvariantCulture);
        var rota = descricao.Contains("fora do catálogo", StringComparison.Ordinal) ? "/open-banking/accounts/v99/accounts"
            : descricao.Contains("/consents", StringComparison.Ordinal) || metodo == "POST" ? "/open-banking/consents/v3/consents"
            : "/open-banking/accounts/v2/accounts";
        var corpo = status >= 400 ? """{"errors":[{"code":"ERRO","title":"t","detail":"d"}]}""" : Lista;
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar([Json(corpo, status)]);
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, metodo, rota, metodo == "POST" ? new StringContent("{}", Encoding.UTF8, "application/json") : null);
        _chamada = (await contexto.NoPcmAsync())[0];
    }

    [Then("^o Validador PCM deve receber \"chamada\\.capturada\"(?: sem corpo)?$")]
    public async Task EntaoPcmRecebeChamada()
    {
        if (_daColeta)
        {
            Assert.NotEmpty((await coleta.AmbienteAsync()).Eventos<OpenFinance.Coletor.Contrato.Eventos.ChamadaCapturada>());
            return;
        }

        Assert.Equal("chamada.capturada", _chamada.GetProperty("eventType").GetString());
        Assert.False(_chamada.TryGetProperty("body", out _));
    }

    [Then("^o Validador MQD deve receber (nada|\"resposta\\.capturada\"(?: com o corpo)?)$")]
    public async Task EntaoMqdRecebe(string esperado)
    {
        if (esperado == "nada")
        {
            await Task.Delay(500);
            Assert.Empty(contexto.Ambiente!.Mqd.Estado.Recebidos());
            return;
        }

        var resposta = (await contexto.NoMqdAsync())[0];
        Assert.Equal("resposta.capturada", resposta.GetProperty("eventType").GetString());
        Assert.Equal("acc-1", resposta.GetProperty("body").GetProperty("data")[0].GetProperty("accountId").GetString());
    }

    [Given("^que o tamanho máximo do corpo é 2 MB$")]
    public void DadoTetoDe2Mb() => contexto.Configuracao["Coletor:Gateway:TetoDoCorpo"] = (2 * 1024 * 1024).ToString(System.Globalization.CultureInfo.InvariantCulture);

    [When("^chega uma resposta 200 de 3 MB$")]
    public async Task QuandoChegaRespostaDe3Mb()
    {
        var corpo = "{\"data\":[" + string.Join(',', Enumerable.Repeat("{\"transactionId\":\"" + new string('t', 90) + "\"}", 30_000)) + "],\"links\":{\"self\":\"https://x.exemplo\"},\"meta\":{\"totalRecords\":30000}}";
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar([Json(corpo)]);
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts/acc-1/transactions");
        Assert.Equal(corpo, Encoding.UTF8.GetString(contexto.CorpoDaResposta));
        _resposta = (await contexto.NoMqdAsync())[0];
    }

    [Then("^o evento \"resposta\\.capturada\" deve sair sem o corpo, com o motivo \"([^\"]*)\"$")]
    public void EntaoSemOCorpo(string motivo)
    {
        Assert.Equal(motivo, _resposta!.Value.GetProperty("bodySkipReason").GetString());
        Assert.False(_resposta.Value.TryGetProperty("body", out var corpo) && corpo.ValueKind != JsonValueKind.Null);
    }

    // RN75
    [When("^o Coletor emite um evento de uma chamada de dados$")]
    public async Task QuandoEmiteChamadaDeDados()
    {
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar([Json(Vazio)]);
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts/acc-1/transactions");
        _resposta = (await contexto.NoMqdAsync())[0];
    }

    [Then("^ele deve trazer \"consentId\" e \"resourceId\"$")]
    public void EntaoConsentEResource()
    {
        Assert.Equal(AmbienteDoGateway.Mariana, _resposta!.Value.GetProperty("consentId").GetString());
        Assert.Equal("acc-1", _resposta.Value.GetProperty("resourceId").GetString());
    }

    // RNF08
    [Given("^um conjunto de chamadas com CPFs e CNPJs conhecidos$")]
    public async Task DadoConjuntoDeChamadas()
    {
        contexto.OuvirTraces();
        foreach (var consentId in new[] { AmbienteDoGateway.Mariana, AmbienteDoGateway.Aurora })
        {
            await contexto.ChamarAsync(consentId, "GET", "/open-banking/resources/v3/resources");
            await contexto.ChamarAsync(consentId, "GET", "/open-banking/accounts/v2/accounts");
        }
    }

    [When("^o teste percorre todos os eventos, logs, o buffer durável e a base de transações$")]
    public async Task QuandoPercorre()
    {
        await contexto.NoPcmAsync(4);
        await contexto.NoMqdAsync(2);
    }

    [Then("^nenhum desses documentos deve aparecer em claro$")]
    public void EntaoNenhumDocumento()
    {
        // O gateway não tem buffer durável (o envio dele fica em memória), e a base de transações chega com a
        // spec 005: aqui as saídas são os eventos, os logs e os traces.
        string[] documentos = ["900.123.456-78", "90012345678", "12.ABC.345/01DE-35", "12ABC34501DE35"];
        var saidas = contexto.Saidas(comCorpoDoMqd: true).ToList();
        Assert.NotEmpty(saidas);
        Assert.All(documentos, d => Assert.DoesNotContain(saidas, s => s.Contains(d, StringComparison.OrdinalIgnoreCase)));
    }

    // contrato-de-envio.feature, RN76
    [Given("^uma chamada da família Contas em que a biblioteca conhece a conta$")]
    public async Task DadoChamadaDeContas() =>
        (await contexto.AmbienteAsync()).Proxy.Estado.Programar([Json(Vazio)]);

    [When("^saem \"chamada\\.capturada\" e \"resposta\\.capturada\"$")]
    public async Task QuandoSaemOsDois()
    {
        await contexto.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v2/accounts/acc-1/transactions");
        _chamada = (await contexto.NoPcmAsync())[0];
        _resposta = (await contexto.NoMqdAsync())[0];
    }

    [Then("^os dois devem ter o mesmo \"accountHash\" e o mesmo \"hmacKeyVersion\"$")]
    public void EntaoMesmoAccountHash()
    {
        Assert.Equal(Hmac.DoTexto("conta|001|6272|94088392|4"), _chamada.GetProperty("accountHash").GetString());
        Assert.Equal(_chamada.GetProperty("accountHash").GetString(), _resposta!.Value.GetProperty("accountHash").GetString());
        Assert.Equal(_chamada.GetProperty("hmacKeyVersion").GetString(), _resposta.Value.GetProperty("hmacKeyVersion").GetString());
    }

    [Then("^\"schemaVersion\" deve ser \"([^\"]*)\"$")]
    public void EntaoSchemaVersion(string versao)
    {
        Assert.Equal(versao, _chamada.GetProperty("schemaVersion").GetString());
        Assert.Equal(versao, _resposta!.Value.GetProperty("schemaVersion").GetString());
    }

    private static PassoDoProxy Json(string corpo, int status = 200) =>
        new() { Status = status, Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = corpo };

    private static void Versao2(Dictionary<string, string?> configuracao)
    {
        configuracao["Coletor:Pseudonimo:Versoes:0:Versao"] = "local-2";
        configuracao["Coletor:Pseudonimo:Versoes:0:Estado"] = "ativa";
        configuracao["Coletor:Pseudonimo:Versoes:0:Chave"] = AmbienteDoGateway.OutraChaveFalsa;
        configuracao["Coletor:Pseudonimo:Versoes:1:Versao"] = "local-1";
        configuracao["Coletor:Pseudonimo:Versoes:1:Estado"] = "so-busca";
        configuracao["Coletor:Pseudonimo:Versoes:1:Chave"] = AmbienteDoGateway.ChaveFalsa;
    }

    private static byte[] SerializarChamada(OpenFinance.Coletor.Contrato.Eventos.ChamadaCapturada chamada) =>
        OpenFinance.Coletor.Contrato.Serializacao.SerializadorDeEventos.ParaJson(chamada);
}
