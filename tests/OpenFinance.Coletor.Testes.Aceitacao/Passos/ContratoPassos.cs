using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Contrato.Serializacao;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Passos de contrato-de-envio.feature (UC14, RN60, RN61, RN66).</summary>
[Binding]
public sealed class ContratoPassos(ContextoDoEnvio contexto, ContextoDoGateway gateway)
{
    private readonly List<JsonElement> _emitidos = [];
    private Evento? _preparado;
    private JsonElement _saida;
    private string _corpoOriginal = string.Empty;
    private (Evento Primeiro, Evento Segundo, Evento Outro)? _fatos;
    private string _versao = string.Empty;
    private string _novaVersao = string.Empty;
    private string _mudanca = string.Empty;
    private ValidadorDeEsquema? _validadorAnterior;
    private string? _resultadoDaValidacao;

    [When("^a biblioteca emite qualquer evento$")]
    public void QuandoEmiteQualquerEvento()
    {
        foreach (var evento in new Evento[] { Exemplos.Chamada(), Exemplos.Resposta(), Exemplos.Paginacao("c-1") })
        {
            _emitidos.Add(Json(evento));
        }
    }

    [Then("^ele deve ter \"eventId\", \"eventType\", \"schemaVersion\", \"source\", \"environment\", \"producer\" e \"producedAt\"$")]
    public void EntaoEnvelope()
    {
        string[] campos = ["eventId", "eventType", "schemaVersion", "source", "environment", "producer", "producedAt"];
        Assert.All(_emitidos, e => Assert.All(campos, c => Assert.True(e.TryGetProperty(c, out _), $"falta {c}")));
        Assert.All(_emitidos, e => Assert.Equal(VersaoDoContrato.Atual, e.GetProperty("schemaVersion").GetString()));
    }

    [Given("^que a Instituição A chamou o Banco Estável em \"([^\"]*)\" e recebeu (\\d+) em (\\d+) ms$")]
    public void DadoChamada(string caminho, int status, int milissegundos) =>
        _preparado = Exemplos.Chamada(statusCode: status) with { Path = "/open-banking" + caminho, ProcessTimespan = milissegundos };

    [Given("^uma resposta 200 de (\\d+) KB em \"([^\"]*)\"$")]
    public void DadoResposta(int kb, string caminho)
    {
        _corpoOriginal = Exemplos.CorpoDeTransacoes(kb);
        _preparado = Exemplos.Resposta(page: 2, corpo: _corpoOriginal) with { Endpoint = "/open-banking" + caminho };
    }

    [When("^sai o evento \"([^\"]*)\"$")]
    public void QuandoSaiOEvento(string tipo)
    {
        if (gateway.RegistroDeDominio is not null)
        {
            // captura-de-trafego.feature (RN06): o evento sai do registro da chamada, pelo montador do gateway.
            CapturaPassos.MontarDoRegistro(gateway);
            Assert.Equal(tipo, gateway.EventoDoDominio!.Value.GetProperty("eventType").GetString());
            return;
        }

        var evento = _preparado ?? (tipo == TiposDeEvento.PaginacaoConcluida ? Exemplos.Paginacao("c-1") : null);
        Assert.NotNull(evento);
        Assert.Equal(tipo, evento.EventType);
        _saida = Json(evento);
        Assert.Null(new ValidadorDeEsquema().Validar(tipo, _saida));
    }

    [Then("^ele deve ter \"role\" \"CLIENT\", \"clientOrgId\", \"serverOrgId\", \"httpMethod\", \"endpoint\", \"statusCode\" 200, o \"outcome\" \"response\", \"timestamp\", \"processTimespan\" e \"fapiInteractionId\"$")]
    public void EntaoCamposDoPcm()
    {
        Assert.Equal(Papeis.Client, _saida.GetProperty("role").GetString());
        Assert.Equal(Exemplos.InstituicaoA.ToString("D"), _saida.GetProperty("clientOrgId").GetString());
        Assert.Equal(Exemplos.BancoEstavel.ToString("D"), _saida.GetProperty("serverOrgId").GetString());
        Assert.Equal("GET", _saida.GetProperty("httpMethod").GetString());
        Assert.NotEmpty(_saida.GetProperty("endpoint").GetString()!);
        Assert.Equal(200, _saida.GetProperty("statusCode").GetInt32());
        Assert.Equal(Desfechos.Response, _saida.GetProperty("outcome").GetString());
        Assert.Equal(320, _saida.GetProperty("processTimespan").GetInt64());
        Assert.True(_saida.TryGetProperty("timestamp", out _));
        Assert.True(_saida.TryGetProperty("fapiInteractionId", out _));
    }

    [Then("^ele não deve ter corpo nem query string$")]
    public void EntaoSemCorpo()
    {
        Assert.False(_saida.TryGetProperty("body", out _));
        Assert.False(_saida.TryGetProperty("query", out _));
        Assert.DoesNotContain("?", _saida.GetProperty("path").GetString(), StringComparison.Ordinal);
    }

    [Then("^o corpo deve estar inteiro, sem truncar$")]
    public void EntaoCorpoInteiro()
    {
        using var original = JsonDocument.Parse(_corpoOriginal);
        Assert.Equal(original.RootElement.GetRawText(), _saida.GetProperty("body").GetRawText());
        Assert.Equal(Encoding.UTF8.GetByteCount(_corpoOriginal), _saida.GetProperty("bodyBytes").GetInt64());
    }

    [Then("^o evento deve ter a query string e o \"x-fapi-interaction-id\" enviado e o recebido$")]
    public void EntaoQueryEFapi()
    {
        Assert.NotEmpty(_saida.GetProperty("query").GetString()!);
        Assert.NotEmpty(_saida.GetProperty("fapiInteractionId").GetString()!);
        Assert.NotEmpty(_saida.GetProperty("receivedFapiInteractionId").GetString()!);
    }

    [Then("^ele deve ter o \"correlationId\", o \"firstFapiInteractionId\", as páginas, o total declarado, os registros recebidos e os identificadores por página$")]
    public void EntaoResumoDaPaginacao()
    {
        Assert.Equal("c-1", _saida.GetProperty("correlationId").GetString());
        Assert.True(_saida.TryGetProperty("firstFapiInteractionId", out _));
        var paginas = _saida.GetProperty("pages");
        Assert.True(paginas.GetArrayLength() > 0);
        foreach (var pagina in paginas.EnumerateArray())
        {
            Assert.True(pagina.TryGetProperty("totalRecordsDeclared", out _));
            Assert.True(pagina.GetProperty("records").GetInt32() >= 0);
            Assert.True(pagina.GetProperty("recordIds").GetArrayLength() > 0);
        }
    }

    [Given("^o mesmo fato emitido duas vezes$")]
    public void DadoMesmoFato()
    {
        var captura = Guid.NewGuid();
        _fatos = (Exemplos.Chamada(captureId: captura), Exemplos.Chamada(captureId: captura), Exemplos.Chamada(captureId: Guid.NewGuid()));
    }

    [Then("^os dois eventos devem ter o mesmo \"eventId\"$")]
    public void EntaoMesmoEventId() => Assert.Equal(_fatos!.Value.Primeiro.EventId, _fatos.Value.Segundo.EventId);

    [Then("^fatos diferentes devem ter \"eventId\" diferentes$")]
    public void EntaoEventIdsDiferentes() => Assert.NotEqual(_fatos!.Value.Primeiro.EventId, _fatos.Value.Outro.EventId);

    [When("^um evento não chega ao ingestor por qualquer motivo$")]
    public async Task QuandoNaoChega()
    {
        contexto.Medidas = new Medidas();
        contexto.Ambiente = await AmbienteDeEnvio.CriarAsync(medidores: contexto.Medidas.Fabrica);
        contexto.Ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 413 }]);
        contexto.Ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        await contexto.Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
    }

    [Then("^o descarte deve estar contado na métrica com o motivo$")]
    public void EntaoDescarteContado() =>
        Assert.Equal(1, contexto.Medidas!.Soma("coletor.envio.descartes", ("motivo", "evento_grande_demais")));

    [Given("^que o contrato está na versão \"([^\"]*)\"$")]
    public void DadoVersao(string versao) => _versao = versao;

    [When("^a mudança é \"([^\"]*)\"$")]
    public void QuandoMudanca(string mudanca)
    {
        _mudanca = mudanca;
        _novaVersao = RegrasDeVersao.Proxima(_versao, mudanca);
    }

    [Then("^a nova versão deve ser \"([^\"]*)\"$")]
    public void EntaoNovaVersao(string esperada) => Assert.Equal(esperada, _novaVersao);

    [Then("^os ingestores devem aceitar (.+)$")]
    public void EntaoIngestoresAceitam(string emissao) => Assert.Equal(emissao, RegrasDeVersao.Emissao(_versao, _mudanca));

    [Then("^a mudança deve ser combinada com os dois times (.+)$")]
    public void EntaoCombinada(string transicao) => Assert.Equal(transicao, RegrasDeVersao.Transicao(_versao, _mudanca));

    [When("^uma versão MAJOR é publicada$")]
    public static void QuandoMajor()
    {
        // A regra é de processo: o passo seguinte confere que ela está escrita no contrato de envio.
    }

    [Then("^o contrato deve trazer a data de fim da transição$")]
    public static void EntaoDataDeFim() => Assert.Contains("data de fim escrita aqui", Contrato(), StringComparison.Ordinal);

    [Then("^a transição deve durar pelo menos (\\d+) dias$")]
    public static void EntaoMinimoDeDias(int dias) => Assert.Contains($"dura no mínimo {dias} dias", Contrato(), StringComparison.Ordinal);

    [Given("^um ingestor que valida pela versão 0\\.4\\.0 do contrato$")]
    public void DadoIngestorAnterior() => _validadorAnterior = new ValidadorDeEsquema("0.4.0");

    [When("^chega um evento 0\\.5\\.0 com \"accountHash\"$")]
    public void QuandoChegaComAccountHash()
    {
        var evento = Exemplos.Chamada() with { AccountHash = new string('c', 64), HmacKeyVersion = "v1" };
        _resultadoDaValidacao = _validadorAnterior!.Validar(TiposDeEvento.ChamadaCapturada, Json(evento));
    }

    [Then("^o ingestor deve aceitar o evento e ignorar o campo$")]
    public void EntaoAceitaEIgnora() => Assert.Null(_resultadoDaValidacao);

    private static JsonElement Json(Evento evento) => JsonDocument.Parse(SerializadorDeEventos.ParaJson(evento)).RootElement.Clone();

    private static string Contrato() => File.ReadAllText(Repositorio.Caminho("docs", "01-requisitos", "contrato-de-envio.md"));
}

/// <summary>As regras de versão do UC14, para os cenários de versionamento.</summary>
internal static class RegrasDeVersao
{
    public static string Proxima(string versao, string mudanca)
    {
        var partes = versao.Split('.').Select(int.Parse).ToArray();
        var quebra = mudanca is "campo removido" or "sentido de um campo mudado";
        if (mudanca == "correção de texto ou de exemplo")
        {
            return $"{partes[0]}.{partes[1]}.{partes[2] + 1}";
        }

        // Antes da 1.0.0, a mudança que quebra também sobe o MINOR.
        return quebra && partes[0] >= 1 ? $"{partes[0] + 1}.0.0" : $"{partes[0]}.{partes[1] + 1}.0";
    }

    public static string Emissao(string versao, string mudanca) =>
        Proxima(versao, mudanca).Split('.')[0] != versao.Split('.')[0] ? "as duas versões durante a transição" : "só a versão nova";

    public static string Transicao(string versao, string mudanca) =>
        mudanca is "campo removido" or "sentido de um campo mudado" && versao.StartsWith("0.", StringComparison.Ordinal)
            ? "sem a transição de 30 dias"
            : "sem transição";
}
