using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Contrato.Serializacao;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Unidade.Contrato;

/// <summary>T016: o eventId em UUID v5 com o namespace do Coletor (RN61, research R2).</summary>
public class IdDoEventoTests
{
    private static readonly Guid Captura = new("11111111-2222-4333-8444-555555555555");

    [Theory]
    [InlineData(TiposDeEvento.ChamadaCapturada, "5ee05bd0-eb31-561e-9b37-485cad35b25d")]
    [InlineData(TiposDeEvento.RespostaCapturada, "9c0bca7d-52e9-572b-979c-8c0346d8288f")]
    public void Os_vetores_do_contrato_conferem(string eventType, string esperado) =>
        Assert.Equal(new Guid(esperado), IdDoEvento.De(eventType, Captura));

    [Fact]
    public void O_vetor_da_paginacao_confere() =>
        Assert.Equal(new Guid("4a828e05-2bb4-5078-a2be-70238bdb7827"), IdDoEvento.DaPaginacao("c-0001"));

    [Fact]
    public void O_mesmo_fato_da_o_mesmo_valor_e_fatos_diferentes_dao_valores_diferentes()
    {
        Assert.Equal(IdDoEvento.De(TiposDeEvento.ChamadaCapturada, Captura), IdDoEvento.De(TiposDeEvento.ChamadaCapturada, Captura));
        Assert.NotEqual(IdDoEvento.De(TiposDeEvento.ChamadaCapturada, Captura), IdDoEvento.De(TiposDeEvento.ChamadaCapturada, Guid.NewGuid()));
        Assert.NotEqual(IdDoEvento.DaPaginacao("c-1"), IdDoEvento.DaPaginacao("c-2"));
    }

    [Fact]
    public void O_valor_e_um_uuid_versao_5_variante_rfc()
    {
        var texto = IdDoEvento.De(TiposDeEvento.ChamadaCapturada, Guid.NewGuid()).ToString("D");
        Assert.Equal('5', texto[14]);
        Assert.Contains(texto[19], "89ab");
    }

    [Fact]
    public void Nome_vazio_e_recusado()
    {
        Assert.Throws<ArgumentException>(() => IdDoEvento.De("", Captura));
        Assert.Throws<ArgumentException>(() => IdDoEvento.DaPaginacao(""));
    }
}

/// <summary>T009: os esquemas de contratos/envio/0.5.0 e um caso inválido por regra (research R3).</summary>
public class EsquemasTests
{
    private static readonly ValidadorDeEsquema Validador = new();

    [Fact]
    public void Os_cinco_esquemas_estao_embutidos_e_carregam()
    {
        Assert.Equal(5, EsquemasDoContrato.Nomes.Count);
        Assert.All(EsquemasDoContrato.Nomes, nome => Assert.Contains("$schema", EsquemasDoContrato.Ler(nome), StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => EsquemasDoContrato.Abrir("nao-existe"));
    }

    [Fact]
    public void Um_evento_valido_de_cada_tipo_passa()
    {
        Assert.Null(Validar(Exemplos.Chamada()));
        Assert.Null(Validar(Exemplos.Resposta()));
        Assert.Null(Validar(Exemplos.Paginacao("c-1")));
        Assert.Null(Validador.Validar("resposta-do-ingestor", Json("""{"rejected":[{"index":0,"reason":"x"}]}""")));
        Assert.Null(Validador.Validar("resposta-do-ingestor", Json("{}")));
    }

    public static TheoryData<string, string> Invalidos => new()
    {
        { "chamada.capturada", """{"body":{}}""" },
        { "chamada.capturada", """{"query":"a=1"}""" },
        { "chamada.capturada", """{"documentHash":"%HASH%"}""" },
        { "chamada.capturada", """{"statusCode":0}""" },
        { "chamada.capturada", """{"producedAt":"2026-11-24T10:00:00Z"}""" },
        { "chamada.capturada", """{"$remover":"clientSSId"}""" },
        { "chamada.capturada", """{"$remover":"eventId"}""" },
        { "resposta.capturada", """{"$remover":"body"}""" },
        { "resposta.capturada", """{"bodySkipReason":"corpo_grande_demais"}""" },
        { "paginacao.concluida", """{"pages":[]}""" },
        { "paginacao.concluida", """{"role":"SERVER"}""" },
        { "resposta-do-ingestor", """{"rejected":[{"index":-1,"reason":"x"}]}""" },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public void Um_evento_invalido_por_regra_e_recusado(string esquema, string mudanca)
    {
        var baseDoCaso = esquema switch
        {
            "chamada.capturada" => SerializadorDeEventos.ParaJson(Exemplos.Chamada()),
            "resposta.capturada" => SerializadorDeEventos.ParaJson(Exemplos.Resposta()),
            "paginacao.concluida" => SerializadorDeEventos.ParaJson(Exemplos.Paginacao("c-1")),
            _ => Encoding.UTF8.GetBytes("{}"),
        };
        var objeto = System.Text.Json.Nodes.JsonNode.Parse(baseDoCaso)!.AsObject();
        var alteracao = System.Text.Json.Nodes.JsonNode.Parse(mudanca.Replace("%HASH%", new string('a', 64), StringComparison.Ordinal))!.AsObject();
        foreach (var (nome, valor) in alteracao.ToList())
        {
            if (nome == "$remover")
            {
                objeto.Remove(valor!.GetValue<string>());
            }
            else
            {
                objeto[nome] = valor?.DeepClone();
            }
        }

        Assert.NotNull(Validador.Validar(esquema, Json(objeto.ToJsonString())));
    }

    private static string? Validar(Evento evento) => Validador.Validar(evento.EventType, Json(Encoding.UTF8.GetString(SerializadorDeEventos.ParaJson(evento))));

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();
}

/// <summary>T017: a serialização no formato do contrato (research R4).</summary>
public class SerializadorDeEventosTests
{
    [Fact]
    public void Datas_saem_em_utc_com_milissegundos()
    {
        var chamada = Exemplos.Chamada() with { Timestamp = new DateTimeOffset(2026, 11, 24, 7, 0, 0, 5, TimeSpan.FromHours(-3)) };
        using var json = Ler(chamada);
        Assert.Equal("2026-11-24T10:00:00.123Z", json.RootElement.GetProperty("producedAt").GetString());
        Assert.Equal("2026-11-24T10:00:00.005Z", json.RootElement.GetProperty("timestamp").GetString());
    }

    [Fact]
    public void Obrigatorio_vazio_aparece_e_opcional_sem_valor_fica_fora()
    {
        var chamada = Exemplos.Chamada() with { StatusCode = null, TimeToFirstByte = null, Endpoint = "", ReceivedFapiInteractionId = "", Outcome = Desfechos.Timeout };
        using var json = Ler(chamada);
        var raiz = json.RootElement;
        Assert.Equal(JsonValueKind.Null, raiz.GetProperty("statusCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, raiz.GetProperty("timeToFirstByte").ValueKind);
        Assert.Equal("", raiz.GetProperty("endpoint").GetString());
        Assert.Equal("", raiz.GetProperty("receivedFapiInteractionId").GetString());
        Assert.False(raiz.TryGetProperty("correlationId", out _));
        Assert.False(raiz.TryGetProperty("documentHash", out _));
        Assert.False(raiz.TryGetProperty("accountHash", out _));
        Assert.False(raiz.TryGetProperty("chaveDeOrdem", out _));
        Assert.Equal("{}", raiz.GetProperty("additionalInfo").GetRawText());
    }

    [Fact]
    public void Ida_e_volta_preserva_o_evento()
    {
        Evento[] eventos = [Exemplos.Chamada(correlationId: "c-1"), Exemplos.Resposta(correlationId: "c-1", page: 2), Exemplos.Paginacao("c-1")];
        foreach (var evento in eventos)
        {
            var json = SerializadorDeEventos.ParaJson(evento);
            var lido = SerializadorDeEventos.DeJson(json);
            Assert.Equal(evento.GetType(), lido.GetType());
            Assert.Equal(json, SerializadorDeEventos.ParaJson(lido));
        }
    }

    [Fact]
    public void Tipo_desconhecido_e_recusado()
    {
        Assert.Throws<JsonException>(() => SerializadorDeEventos.DeJson("""{"eventType":"outro"}"""u8));
        Assert.Throws<JsonException>(() => SerializadorDeEventos.DeJson("{}"u8));
    }

    [Fact]
    public void Resposta_do_ingestor_vazia_ou_invalida_vira_nulo()
    {
        Assert.Null(SerializadorDeEventos.LerResposta([]));
        Assert.Null(SerializadorDeEventos.LerResposta("não é json"u8));
        var resposta = SerializadorDeEventos.LerResposta("""{"rejected":[{"index":1,"reason":"x"}]}"""u8);
        Assert.Equal(new Recusa(1, "x"), Assert.Single(resposta!.Rejected!));
        Assert.Contains("\"rejected\"", Encoding.UTF8.GetString(SerializadorDeEventos.ParaJson(resposta)), StringComparison.Ordinal);
    }

    private static JsonDocument Ler(Evento evento) => JsonDocument.Parse(SerializadorDeEventos.ParaJson(evento));
}

/// <summary>T018: o que cada evento leva e o que nunca leva (US1, cenários 2 a 4; RN73, RN74).</summary>
public class EventosTests
{
    [Fact]
    public void Chamada_capturada_nao_tem_corpo_query_url_nem_documento()
    {
        var nomes = typeof(ChamadaCapturada).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name.ToUpperInvariant()).ToList();
        Assert.DoesNotContain("BODY", nomes);
        Assert.DoesNotContain("QUERY", nomes);
        Assert.DoesNotContain("URL", nomes);
        Assert.DoesNotContain("DOCUMENT", nomes);
        using var json = JsonDocument.Parse(SerializadorDeEventos.ParaJson(Exemplos.Chamada()));
        Assert.False(json.RootElement.TryGetProperty("body", out _));
        Assert.False(json.RootElement.TryGetProperty("query", out _));
    }

    [Fact]
    public void Resposta_de_478_kb_vai_inteira_com_query_e_os_dois_fapi()
    {
        var corpo = Exemplos.CorpoDeTransacoes(478);
        var resposta = Exemplos.Resposta(page: 2, corpo: corpo);
        using var json = JsonDocument.Parse(SerializadorDeEventos.ParaJson(resposta));
        var raiz = json.RootElement;
        using var original = JsonDocument.Parse(corpo);
        Assert.Equal(original.RootElement.GetRawText(), raiz.GetProperty("body").GetRawText());
        Assert.Equal(Encoding.UTF8.GetByteCount(corpo), raiz.GetProperty("bodyBytes").GetInt64());
        Assert.Equal("page=2&page-size=1000", raiz.GetProperty("query").GetString());
        Assert.NotEmpty(raiz.GetProperty("fapiInteractionId").GetString()!);
        Assert.NotEmpty(raiz.GetProperty("receivedFapiInteractionId").GetString()!);
        Assert.False(raiz.TryGetProperty("bodySkipReason", out _));
    }

    [Fact]
    public void Acima_do_teto_o_corpo_nao_vai_e_o_tamanho_real_fica()
    {
        var corpo = Encoding.UTF8.GetBytes(Exemplos.CorpoDeTransacoes(10));
        var resposta = Exemplos.Resposta().ComCorpo(corpo, teto: 1024);
        Assert.Null(resposta.Body);
        Assert.Equal(RespostaCapturada.CorpoGrandeDemais, resposta.BodySkipReason);
        Assert.Equal(corpo.Length, resposta.BodyBytes);

        var dentro = resposta.ComCorpo(corpo, teto: corpo.Length);
        Assert.NotNull(dentro.Body);
        Assert.Null(dentro.BodySkipReason);
    }

    [Fact]
    public void Paginacao_concluida_traz_a_primeira_pagina_e_os_identificadores()
    {
        var paginacao = Exemplos.Paginacao("c-1", paginas: 3);
        Assert.Equal("c-1", paginacao.ChaveDeOrdem);
        Assert.Equal(Papeis.Client, paginacao.Role);
        Assert.Equal(3, paginacao.Pages.Count);
        Assert.All(paginacao.Pages, p => Assert.Equal(2, p.RecordIds.Count));
        Assert.Equal(TiposDeEvento.PaginacaoConcluida, paginacao.EventType);
    }

    [Fact]
    public void A_chave_de_ordem_e_o_correlation_id()
    {
        Assert.Null(Exemplos.Chamada().ChaveDeOrdem);
        Assert.Equal("c-9", Exemplos.Chamada(correlationId: "c-9").ChaveDeOrdem);
        Assert.Equal("c-9", Exemplos.Resposta(correlationId: "c-9").ChaveDeOrdem);
        Assert.Equal(3, TiposDeEvento.Todos.Count);
    }
}
