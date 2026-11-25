using System.Net.Http.Json;
using System.Text.Json;
using OpenFinance.Coletor.ProxyFalso;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>T011: o proxy falso (contracts/proxy-falso.md).</summary>
public sealed class ProxyFalsoTests
{
    [Fact]
    public async Task Sem_roteiro_ecoa_o_consentimento_e_a_rota()
    {
        await using var proxy = await ProxyFalsoApp.IniciarAsync(new OpcoesDoProxyFalso(), TestContext.Current.CancellationToken);
        using var cliente = new HttpClient();
        var resposta = await cliente.GetAsync(new Uri(proxy.Endereco + "/c-1/open-banking/accounts/v2/accounts?page=2"), TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("c-1", corpo.RootElement.GetProperty("data").GetProperty("consentId").GetString());
        Assert.Equal("/open-banking/accounts/v2/accounts", corpo.RootElement.GetProperty("data").GetProperty("rota").GetString());
    }

    [Fact]
    public async Task O_roteiro_responde_em_ordem_e_os_recebidos_trazem_a_requisicao()
    {
        await using var proxy = await ProxyFalsoApp.IniciarAsync(new OpcoesDoProxyFalso { Prefixo = "/of" }, TestContext.Current.CancellationToken);
        var ct = TestContext.Current.CancellationToken;
        using var cliente = new HttpClient();
        var controle = new Uri(proxy.Endereco, "/");
        var roteiro = new[]
        {
            new PassoDoProxy { Status = 201, Cabecalhos = new() { ["Content-Type"] = "application/json", ["x-fapi-interaction-id"] = "abc" }, Corpo = "{\"a\":1}", Vezes = 2 },
            new PassoDoProxy { Status = 404, CorpoBase64 = Convert.ToBase64String("nada"u8.ToArray()), AtrasoMs = 50 },
            new PassoDoProxy { Queda = true },
        };
        (await cliente.PostAsJsonAsync(new Uri(controle, "_falso/roteiro"), roteiro, ProxyFalsoApp.Json, ct)).EnsureSuccessStatusCode();

        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(proxy.Endereco + "/c-2/token?x=1")) { Content = new StringContent("grant_type=client_credentials") };
        pedido.Headers.TryAddWithoutValidation("Authorization", "Bearer token-falso");
        var primeira = await cliente.SendAsync(pedido, ct);
        Assert.Equal(201, (int)primeira.StatusCode);
        Assert.Equal("abc", primeira.Headers.GetValues("x-fapi-interaction-id").Single());
        Assert.Equal("{\"a\":1}", await primeira.Content.ReadAsStringAsync(ct));
        Assert.Equal(201, (int)(await cliente.GetAsync(new Uri(proxy.Endereco + "/c-2/register"), ct)).StatusCode);
        var terceira = await cliente.GetAsync(new Uri(proxy.Endereco + "/c-2/register"), ct);
        Assert.Equal(404, (int)terceira.StatusCode);
        Assert.Equal("nada", await terceira.Content.ReadAsStringAsync(ct));
        await Assert.ThrowsAsync<HttpRequestException>(() => cliente.GetAsync(new Uri(proxy.Endereco + "/c-2/register"), ct));

        var recebidos = await cliente.GetFromJsonAsync<RequisicaoRecebida[]>(new Uri(controle, "_falso/recebidos"), ProxyFalsoApp.Json, ct);
        Assert.Equal(4, recebidos!.Length);
        Assert.Equal("POST", recebidos[0].Metodo);
        Assert.Equal("c-2", recebidos[0].ConsentId);
        Assert.Equal("/token", recebidos[0].Rota);
        Assert.Equal("?x=1", recebidos[0].Query);
        Assert.Equal("Bearer token-falso", recebidos[0].Cabecalhos["Authorization"]);
        Assert.Equal("grant_type=client_credentials", recebidos[0].Corpo);

        (await cliente.DeleteAsync(new Uri(controle, "_falso"), ct)).EnsureSuccessStatusCode();
        Assert.Empty((await cliente.GetFromJsonAsync<RequisicaoRecebida[]>(new Uri(controle, "_falso/recebidos"), ProxyFalsoApp.Json, ct))!);
        Assert.Equal(200, (int)(await cliente.GetAsync(new Uri(proxy.Endereco + "/c-2/register"), ct)).StatusCode);
    }

    [Fact]
    public async Task Corpo_em_blocos_lentos_chega_aos_poucos()
    {
        await using var proxy = await ProxyFalsoApp.IniciarAsync(new OpcoesDoProxyFalso(), TestContext.Current.CancellationToken);
        var ct = TestContext.Current.CancellationToken;
        proxy.Estado.Programar([new PassoDoProxy { Corpo = "0123456789", Blocos = 5, IntervaloEntreBlocosMs = 300 }]);
        using var cliente = new HttpClient();
        using var resposta = await cliente.GetAsync(new Uri(proxy.Endereco + "/c-1/open-banking/x"), HttpCompletionOption.ResponseHeadersRead, ct);
        await using var corpo = await resposta.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[10];
        var lidos = await corpo.ReadAsync(buffer, ct);
        Assert.InRange(lidos, 1, 4);
        var total = lidos;
        while (await corpo.ReadAsync(buffer.AsMemory(total), ct) is var n and > 0)
        {
            total += n;
        }

        Assert.Equal("0123456789", System.Text.Encoding.ASCII.GetString(buffer));
    }

    [Fact]
    public async Task Travar_no_corpo_manda_os_cabecalhos_e_o_primeiro_bloco()
    {
        await using var proxy = await ProxyFalsoApp.IniciarAsync(new OpcoesDoProxyFalso(), TestContext.Current.CancellationToken);
        var ct = TestContext.Current.CancellationToken;
        proxy.Estado.Programar([new PassoDoProxy { Corpo = "abcdef", Blocos = 2, TravarNoCorpo = true }]);
        using var cliente = new HttpClient();
        using var resposta = await cliente.GetAsync(new Uri(proxy.Endereco + "/c-1/open-banking/x"), HttpCompletionOption.ResponseHeadersRead, ct);
        await using var corpo = await resposta.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[6];
        Assert.Equal(3, await corpo.ReadAtLeastAsync(buffer, 3, cancellationToken: ct));
        using var espera = CancellationTokenSource.CreateLinkedTokenSource(ct);
        espera.CancelAfter(300);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await corpo.ReadAtLeastAsync(buffer.AsMemory(3), 1, cancellationToken: espera.Token));
    }

    [Fact]
    public void Opcoes_da_linha_de_comando()
    {
        Assert.Equal(new OpcoesDoProxyFalso { Prefixo = "/x", Porta = 9000, Endereco = "127.0.0.1" }, OpcoesDoProxyFalso.Ler(["--prefixo", "/x", "--porta", "9000", "--endereco", "127.0.0.1"]));
        Assert.Throws<ArgumentException>(() => OpcoesDoProxyFalso.Ler(["--porta"]));
        Assert.Throws<ArgumentException>(() => OpcoesDoProxyFalso.Ler(["--outra"]));
    }
}
