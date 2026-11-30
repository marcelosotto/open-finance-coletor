using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using OpenFinance.Coletor.Contrato.Serializacao;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Envio;

/// <summary>T010 e T019: o ingestor falso responde pelo contrato e valida contra o JSON Schema.</summary>
public sealed class IngestorFalsoTests
{
    [Fact]
    public async Task Array_valido_da_202_sem_rejected_e_fica_em_recebidos()
    {
        await using var falso = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm" }, TestContext.Current.CancellationToken);
        using var cliente = new HttpClient { BaseAddress = falso.Endereco };

        using var resposta = await Postar(cliente, "chamada.capturada", Exemplos.Chamada(), Exemplos.Chamada());

        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        Assert.Null(SerializadorDeEventos.LerResposta(await resposta.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))?.Rejected);
        Assert.Equal(2, falso.Estado.Recebidos().Count);
    }

    [Fact]
    public async Task Evento_invalido_no_meio_vem_em_rejected_na_posicao()
    {
        await using var falso = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm" }, TestContext.Current.CancellationToken);
        using var cliente = new HttpClient { BaseAddress = falso.Endereco };
        var invalido = Encoding.UTF8.GetString(SerializadorDeEventos.ParaJson(Exemplos.Chamada())).Replace("\"statusCode\":200", "\"statusCode\":0", StringComparison.Ordinal);
        var corpo = $"[{Json(Exemplos.Chamada())},{invalido},{Json(Exemplos.Chamada())}]";

        using var resposta = await PostarTexto(cliente, "chamada.capturada", corpo);

        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        var recusa = Assert.Single(SerializadorDeEventos.LerResposta(await resposta.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))!.Rejected!);
        Assert.Equal(1, recusa.Index);
        Assert.Contains("statusCode", recusa.Reason, StringComparison.Ordinal);
        Assert.Equal(2, falso.Estado.Recebidos().Count);
    }

    [Fact]
    public async Task Corpo_que_nao_e_array_da_400_e_tipo_de_outro_destino_da_404()
    {
        await using var falso = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd" }, TestContext.Current.CancellationToken);
        using var cliente = new HttpClient { BaseAddress = falso.Endereco };

        using var naoArray = await PostarTexto(cliente, "resposta.capturada", "{}");
        using var outroDestino = await PostarTexto(cliente, "chamada.capturada", "[]");
        using var naoGzip = new StringContent("[]");
        using var semGzip = await cliente.PostAsync(new Uri("ingestao/v1/resposta.capturada", UriKind.Relative), naoGzip, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, naoArray.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, outroDestino.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, semGzip.StatusCode);
    }

    [Fact]
    public async Task O_roteiro_responde_na_ordem_e_o_controle_zera()
    {
        await using var falso = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd", ExigirCredencial = false }, TestContext.Current.CancellationToken);
        using var cliente = new HttpClient { BaseAddress = falso.Endereco };
        var ct = TestContext.Current.CancellationToken;
        using var roteiro = await cliente.PostAsJsonAsync(
            new Uri("_falso/roteiro", UriKind.Relative),
            new[]
            {
                new PassoDoRoteiro { Status = 503, RetryAfter = "10" },
                new PassoDoRoteiro { Status = 400, Rejected = [new OpenFinance.Coletor.Contrato.Recusa(0, "x")] },
                new PassoDoRoteiro { Status = 401 },
                new PassoDoRoteiro { Status = 413, Vezes = 2 },
                new PassoDoRoteiro { Queda = true },
            },
            IngestorFalsoApp.Json,
            ct);
        Assert.Equal(HttpStatusCode.NoContent, roteiro.StatusCode);

        var corpo = $"[{Json(Exemplos.Resposta())},{Json(Exemplos.Resposta())}]";
        using var r503 = await PostarTexto(cliente, "resposta.capturada", corpo);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r503.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(10), r503.Headers.RetryAfter?.Delta);
        using var r400 = await PostarTexto(cliente, "resposta.capturada", corpo);
        Assert.Equal(HttpStatusCode.BadRequest, r400.StatusCode);
        Assert.Single(SerializadorDeEventos.LerResposta(await r400.Content.ReadAsByteArrayAsync(ct))!.Rejected!);
        using var r401 = await PostarTexto(cliente, "resposta.capturada", corpo);
        Assert.Equal(HttpStatusCode.Unauthorized, r401.StatusCode);
        using var r413a = await PostarTexto(cliente, "resposta.capturada", corpo);
        using var r413b = await PostarTexto(cliente, "resposta.capturada", corpo);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, r413b.StatusCode);
        await Assert.ThrowsAsync<HttpRequestException>(() => PostarTexto(cliente, "resposta.capturada", corpo));
        using var depois = await PostarTexto(cliente, "resposta.capturada", corpo);
        Assert.Equal(HttpStatusCode.Accepted, depois.StatusCode);

        var tentativas = await cliente.GetFromJsonAsync<TentativaRecebida[]>(new Uri("_falso/tentativas", UriKind.Relative), IngestorFalsoApp.Json, ct);
        Assert.Equal(7, tentativas!.Length);
        var recebidos = await cliente.GetFromJsonAsync<EventoRecebido[]>(new Uri("_falso/recebidos", UriKind.Relative), IngestorFalsoApp.Json, ct);
        Assert.Equal(3, recebidos!.Length);

        using var zerar = await cliente.DeleteAsync(new Uri("_falso", UriKind.Relative), ct);
        Assert.Empty(falso.Estado.Recebidos());
        Assert.Empty(falso.Estado.Tentativas());
    }

    [Fact]
    public async Task Com_credencial_exigida_sem_authorization_da_401()
    {
        await using var falso = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm", ExigirCredencial = true }, TestContext.Current.CancellationToken);
        using var cliente = new HttpClient { BaseAddress = falso.Endereco };
        using var resposta = await Postar(cliente, "chamada.capturada", Exemplos.Chamada());
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Versao_anterior_aceita_o_campo_novo_e_um_desconhecido()
    {
        await using var falso = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm", Versao = "0.4.0" }, TestContext.Current.CancellationToken);
        using var cliente = new HttpClient { BaseAddress = falso.Endereco };
        var evento = Exemplos.Chamada() with { AccountHash = new string('b', 64), HmacKeyVersion = "v1" };
        var json = Json(evento).TrimEnd('}') + ",\"campoQueAindaNaoExiste\":1}";

        using var resposta = await PostarTexto(cliente, "chamada.capturada", $"[{json}]");

        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        Assert.Single(falso.Estado.Recebidos());
    }

    [Fact]
    public void Opcoes_da_linha_de_comando()
    {
        var opcoes = OpcoesDoFalso.Ler(["--destino", "pcm", "--versao", "0.4.0", "--porta", "18191", "--endereco", "127.0.0.1", "--exigir-credencial"]);
        Assert.Equal(new OpcoesDoFalso { Destino = "pcm", Versao = "0.4.0", Porta = 18191, Endereco = "127.0.0.1", ExigirCredencial = true }, opcoes);
        Assert.Throws<ArgumentException>(() => OpcoesDoFalso.Ler(["--destino", "outro"]));
        Assert.Throws<ArgumentException>(() => OpcoesDoFalso.Ler(["--nao-existe"]));
        Assert.Throws<ArgumentException>(() => OpcoesDoFalso.Ler(["--porta"]));
    }

    [Fact]
    public async Task Na_carga_guarda_ate_o_teto_e_conta_por_origem_transmissora_endpoint_e_minuto()
    {
        await using var falso = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm", GuardarAte = 1 }, TestContext.Current.CancellationToken);
        using var cliente = new HttpClient { BaseAddress = falso.Endereco };

        using var resposta = await Postar(cliente, "chamada.capturada", Exemplos.Chamada(), Exemplos.Chamada(), Exemplos.Chamada(correlationId: "correlacao-1"));
        var contagem = await cliente.GetFromJsonAsync<ContagemPorMinuto[]>(new Uri("_falso/contagem", UriKind.Relative), IngestorFalsoApp.Json, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        Assert.Single(falso.Estado.Recebidos());
        Assert.Equal(2, contagem!.Length);
        var trafego = contagem.Single(c => c.Source == "trafego");
        Assert.Equal(2, trafego.Eventos);
        Assert.Equal("/open-banking/accounts/v2/accounts", trafego.Endpoint);
        Assert.Equal(0, trafego.Minuto.Second);
        Assert.Equal(TimeSpan.Zero, trafego.Minuto.Offset);
        Assert.Equal(1, contagem.Single(c => c.Source == "coleta").Eventos);

        using var limpar = await cliente.DeleteAsync(new Uri("_falso", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Empty(falso.Estado.Contagem());
    }

    [Fact]
    public void Evento_que_nao_e_chamada_ou_sem_timestamp_nao_conta()
    {
        var estado = new EstadoDoFalso();
        using var semTimestamp = System.Text.Json.JsonDocument.Parse("{\"source\":\"coleta\"}");
        using var outroTipo = System.Text.Json.JsonDocument.Parse("{\"timestamp\":\"2026-11-28T10:00:00Z\"}");

        estado.Receber(new EventoRecebido("1", "chamada.capturada", null, null, DateTimeOffset.UnixEpoch, semTimestamp.RootElement.Clone()));
        estado.Receber(new EventoRecebido("2", "resposta.capturada", null, null, DateTimeOffset.UnixEpoch, outroTipo.RootElement.Clone()));

        Assert.Equal(2, estado.Recebidos().Count);
        Assert.Empty(estado.Contagem());
        Assert.Equal(5, OpcoesDoFalso.Ler(["--guardar-ate", "5"]).GuardarAte);
    }

    private static string Json(OpenFinance.Coletor.Contrato.Eventos.Evento evento) => Encoding.UTF8.GetString(SerializadorDeEventos.ParaJson(evento));

    private static Task<HttpResponseMessage> Postar(HttpClient cliente, string tipo, params OpenFinance.Coletor.Contrato.Eventos.Evento[] eventos) =>
        PostarTexto(cliente, tipo, "[" + string.Join(",", eventos.Select(Json)) + "]");

    private static async Task<HttpResponseMessage> PostarTexto(HttpClient cliente, string tipo, string corpo)
    {
        using var memoria = new MemoryStream();
        await using (var gzip = new GZipStream(memoria, CompressionMode.Compress, leaveOpen: true))
        {
            await gzip.WriteAsync(Encoding.UTF8.GetBytes(corpo));
        }

        using var conteudo = new ByteArrayContent(memoria.ToArray());
        conteudo.Headers.ContentEncoding.Add("gzip");
        conteudo.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        return await cliente.PostAsync(new Uri($"ingestao/v1/{tipo}", UriKind.Relative), conteudo, TestContext.Current.CancellationToken);
    }
}
