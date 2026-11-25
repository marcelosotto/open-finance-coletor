using System.Net;
using System.Text;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A leitura da lista paginada por HTTP (T018, research R9).</summary>
public sealed class ListaHttpTests
{
    [Fact]
    public async Task Segue_o_links_next_relativo_ate_o_fim_pagina_por_pagina()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var falsa = await ListaFalsa.IniciarAsync();
        for (var i = 0; i < 5; i++)
        {
            falsa.Por(Fixtures.Objeto($"urn:bancoestavel:C{i}", Fixtures.BancoEstavel, "https://api.bancoestavel.exemplo", Fixtures.DocumentoDeJoao, "AUTHORISED", Fixtures.Base, null, false));
        }

        using var cliente = new HttpClient();
        var lista = new ListaHttp(cliente, Opcoes(falsa.Endereco, 2));
        var paginas = new List<int>();
        await foreach (var pagina in lista.LerAsync(null, ct))
        {
            paginas.Add(pagina.Count);
        }

        Assert.Equal([2, 2, 1], paginas);
        Assert.All(falsa.Pedidos, p => Assert.DoesNotContain("atualizadoDesde", p, StringComparison.Ordinal));
        Assert.Contains("tamanho=2", falsa.Pedidos.First(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leva_o_atualizadoDesde_e_traz_so_o_que_mudou()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var falsa = await ListaFalsa.IniciarAsync();
        falsa.Por(Fixtures.Mariana());
        falsa.Por(Fixtures.Joao(atualizadoEm: Fixtures.Base.AddHours(1)));

        using var cliente = new HttpClient();
        var itens = new List<string>();
        await foreach (var pagina in new ListaHttp(cliente, Opcoes(falsa.Endereco, 500)).LerAsync(Fixtures.Base.AddMinutes(30), ct))
        {
            itens.AddRange(pagina.Select(i => i.GetProperty("consentId").GetString()!));
        }

        Assert.Equal(["urn:bancoestavel:JOAO0001"], itens);
        Assert.Contains("atualizadoDesde=2026-11-25T10%3A30%3A00.000Z", falsa.Pedidos.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uma_falha_na_segunda_pagina_lanca_depois_de_entregar_a_primeira()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var falsa = await ListaFalsa.IniciarAsync();
        falsa.Por(Fixtures.Mariana());
        falsa.Por(Fixtures.Joao());
        falsa.Por(Fixtures.Carla());
        falsa.FalharNaPagina = 2;

        using var cliente = new HttpClient();
        var entregues = 0;
        var erro = await Assert.ThrowsAsync<FalhaDaListaException>(async () =>
        {
            await foreach (var pagina in new ListaHttp(cliente, Opcoes(falsa.Endereco, 2)).LerAsync(null, ct))
            {
                entregues += pagina.Count;
            }
        });

        Assert.Equal(2, entregues);
        Assert.Contains("503", erro.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"dados": []}""")]
    [InlineData("""[1, 2]""")]
    [InlineData("""nao e json""")]
    public async Task Uma_pagina_fora_do_contrato_lanca(string corpo)
    {
        var ct = TestContext.Current.CancellationToken;
        using var cliente = new HttpClient(new RespostaFixa(HttpStatusCode.OK, corpo));

        await Assert.ThrowsAsync<FalhaDaListaException>(async () =>
        {
            await foreach (var _ in new ListaHttp(cliente, Opcoes(new Uri("http://lista.exemplo/consentimentos"), 10)).LerAsync(null, ct))
            {
            }
        });
    }

    [Fact]
    public async Task Uma_lista_fora_do_ar_lanca()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cliente = new HttpClient(new RespostaFixa(null, null));

        await Assert.ThrowsAsync<FalhaDaListaException>(async () =>
        {
            await foreach (var _ in new ListaHttp(cliente, Opcoes(new Uri("http://lista.exemplo/consentimentos"), 10)).LerAsync(null, ct))
            {
            }
        });
    }

    [Fact]
    public void A_primeira_pagina_mantem_a_consulta_do_endereco()
    {
        var uri = ListaHttp.PrimeiraPagina(new Uri("http://lista.exemplo/consentimentos?origem=coletor"), 10, null);

        Assert.Equal("?origem=coletor&pagina=1&tamanho=10", uri.Query);
    }

    private static OpcoesDosConsentimentos Opcoes(Uri lista, int tamanho) => new() { Lista = { Url = lista.ToString(), Tamanho = tamanho } };

    private sealed class RespostaFixa(HttpStatusCode? status, string? corpo) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            status is { } s
                ? Task.FromResult(new HttpResponseMessage(s) { Content = new StringContent(corpo ?? string.Empty, Encoding.UTF8, "application/json") })
                : throw new HttpRequestException(HttpRequestError.ConnectionError, "fora do ar");
    }
}
