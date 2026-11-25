using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.ProxyFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>T017: o repasse ao proxy (US1, cenários 1 a 4; G1).</summary>
public sealed class RepasseTests
{
    [Fact]
    public async Task Get_com_query_e_post_com_corpo_chegam_iguais_ao_proxy()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        using var get = new HttpRequestMessage(HttpMethod.Get, AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts?page=2&page-size=25"));
        get.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "token-falso-1");
        get.Headers.TryAddWithoutValidation("x-fapi-interaction-id", "d6f4b5e2-6a3f-4c4d-9a51-1f0a2a6b7c8d");
        get.Headers.TryAddWithoutValidation("x-proprio", "valor");
        Assert.Equal(HttpStatusCode.OK, (await ambiente.Cliente.SendAsync(get, ct)).StatusCode);

        using var post = new HttpRequestMessage(HttpMethod.Post, AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/consents/v3/consents"))
        {
            Content = new StringContent("""{"data":{"permissions":["ACCOUNTS_READ"]}}""", Encoding.UTF8, "application/json"),
        };
        post.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "token-falso-2");
        await ambiente.Cliente.SendAsync(post, ct);

        var recebidos = ambiente.Proxy.Estado.Recebidos();
        Assert.Equal(2, recebidos.Count);
        Assert.Equal(("GET", AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts", "?page=2&page-size=25"), (recebidos[0].Metodo, recebidos[0].ConsentId, recebidos[0].Rota, recebidos[0].Query));
        Assert.Equal("Bearer token-falso-1", recebidos[0].Cabecalhos["Authorization"]);
        Assert.Equal("d6f4b5e2-6a3f-4c4d-9a51-1f0a2a6b7c8d", recebidos[0].Cabecalhos["x-fapi-interaction-id"]);
        Assert.Equal("valor", recebidos[0].Cabecalhos["x-proprio"]);
        Assert.Equal(("POST", "/open-banking/consents/v3/consents"), (recebidos[1].Metodo, recebidos[1].Rota));
        Assert.Equal("""{"data":{"permissions":["ACCOUNTS_READ"]}}""", recebidos[1].Corpo);
        Assert.Equal("Bearer token-falso-2", recebidos[1].Cabecalhos["Authorization"]);
        Assert.StartsWith("application/json", recebidos[1].Cabecalhos["Content-Type"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resposta_binaria_de_3_mb_e_gzip_chegam_byte_a_byte_iguais()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        var binario = new byte[3 * 1024 * 1024];
        new Random(3).NextBytes(binario);
        var gzip = Comprimir("""{"data":[{"accountId":"acc-1"}],"links":{"self":"https://x.exemplo"},"meta":{"totalRecords":1}}""");
        ambiente.Proxy.Estado.Programar(
        [
            new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/octet-stream", ["x-proprio"] = "a" }, CorpoBase64 = Convert.ToBase64String(binario), Blocos = 7 },
            new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json", ["Content-Encoding"] = "gzip" }, CorpoBase64 = Convert.ToBase64String(gzip) },
        ]);

        using var primeira = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/x/v1/arquivo"), ct);
        Assert.Equal(binario, await primeira.Content.ReadAsByteArrayAsync(ct));
        Assert.Equal("application/octet-stream", primeira.Content.Headers.ContentType!.MediaType);
        Assert.Equal("a", primeira.Headers.GetValues("x-proprio").Single());

        using var segunda = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct);
        Assert.Equal("gzip", segunda.Content.Headers.ContentEncoding.Single());
        Assert.Equal(gzip, await segunda.Content.ReadAsByteArrayAsync(ct));
    }

    [Theory]
    [InlineData(404)]
    [InlineData(422)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task Erros_do_proxy_voltam_iguais(int status)
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var corpo = $$"""{"errors":[{"code":"ERRO_{{status}}","title":"t","detail":"d"}]}""";
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Status = status, Cabecalhos = new() { ["Content-Type"] = "application/json", ["Retry-After"] = "5" }, Corpo = corpo }]);
        using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), TestContext.Current.CancellationToken);
        Assert.Equal(status, (int)resposta.StatusCode);
        Assert.Equal(corpo, await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("5", resposta.Headers.GetValues("Retry-After").Single());
    }

    [Fact(Timeout = 60_000)]
    public async Task Proxy_que_nao_manda_os_cabecalhos_da_504_em_15_s_de_relogio()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync(relogioFalso: true);
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { AtrasoMs = 120_000 }]);
        var chamada = ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), TestContext.Current.CancellationToken);
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => ambiente.Proxy.Estado.Recebidos().Count == 1));
        Assert.False(chamada.IsCompleted);

        await AvancarAte(ambiente, chamada);
        using var resposta = await chamada;
        Assert.Equal(HttpStatusCode.GatewayTimeout, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType!.MediaType);
    }

    [Fact(Timeout = 60_000)]
    public async Task Proxy_que_trava_no_meio_do_corpo_tem_a_leitura_encerrada_e_o_evento_sai_como_timeout()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync(relogioFalso: true);
        var ct = TestContext.Current.CancellationToken;
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = "{\"data\":[1,2,3,4]}", Blocos = 2, TravarNoCorpo = true }]);
        using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), HttpCompletionOption.ResponseHeadersRead, ct);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var corpo = await resposta.Content.ReadAsStreamAsync(ct);
        var leitura = Task.Run(async () =>
        {
            using var memoria = new MemoryStream();
            await corpo.CopyToAsync(memoria, ct);
            return memoria.Length;
        }, ct);

        await AvancarAte(ambiente, leitura);
        await Assert.ThrowsAnyAsync<Exception>(() => leitura);

        var eventos = await ambiente.EsperarAsync(ambiente.Pcm.Estado, 1);
        var evento = Assert.Single(eventos).Evento;
        Assert.Equal("timeout", evento.GetProperty("outcome").GetString());
        Assert.Equal(408, evento.GetProperty("statusCode").GetInt32());
    }

    [Fact]
    public async Task Queda_do_proxy_da_502()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Queda = true }]);
        using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadGateway, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType!.MediaType);
    }

    [Theory]
    [InlineData("/gateway/c-1")]
    [InlineData("/gateway/c-1/")]
    [InlineData("/gateway/c-1/accounts/v2/accounts")]
    [InlineData("/gateway/c-1/tokens")]
    [InlineData("/gateway/")]
    public async Task Url_fora_do_formato_da_400_e_o_proxy_nao_recebe_nada(string url)
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        using var resposta = await ambiente.Cliente.GetAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType!.MediaType);
        using var problema = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(400, problema.RootElement.GetProperty("status").GetInt32());
        Assert.Empty(ambiente.Proxy.Estado.Recebidos());
    }

    [Fact]
    public async Task Cabecalhos_de_salto_nao_passam_em_nenhum_sentido()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json", ["Keep-Alive"] = "timeout=5", ["Proxy-Connection"] = "x", ["x-fica"] = "1" }, Corpo = "{}" }]);
        using var pedido = new HttpRequestMessage(HttpMethod.Get, AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"));
        pedido.Headers.TryAddWithoutValidation("Keep-Alive", "timeout=5");
        pedido.Headers.TryAddWithoutValidation("Proxy-Connection", "keep-alive");
        pedido.Headers.TryAddWithoutValidation("Trailer", "x");
        using var resposta = await ambiente.Cliente.SendAsync(pedido, ct);

        var recebido = Assert.Single(ambiente.Proxy.Estado.Recebidos());
        Assert.False(recebido.Cabecalhos.ContainsKey("Keep-Alive"));
        Assert.False(recebido.Cabecalhos.ContainsKey("Proxy-Connection"));
        Assert.False(recebido.Cabecalhos.ContainsKey("Trailer"));
        Assert.False(recebido.Cabecalhos.ContainsKey("traceparent"));
        Assert.False(resposta.Headers.Contains("Keep-Alive"));
        Assert.False(resposta.Headers.Contains("Proxy-Connection"));
        Assert.Equal("1", resposta.Headers.GetValues("x-fica").Single());
    }

    /// <summary>Anda o relógio falso de 16 em 16 s até a tarefa terminar.</summary>
    internal static async Task AvancarAte(AmbienteDoGateway ambiente, Task tarefa)
    {
        for (var i = 0; i < 100 && !tarefa.IsCompleted; i++)
        {
            ambiente.Relogio!.Advance(TimeSpan.FromSeconds(16));
            await Task.WhenAny(tarefa, Task.Delay(100));
        }
    }

    private static byte[] Comprimir(string texto)
    {
        using var saida = new MemoryStream();
        using (var gzip = new GZipStream(saida, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(texto));
        }

        return saida.ToArray();
    }
}
