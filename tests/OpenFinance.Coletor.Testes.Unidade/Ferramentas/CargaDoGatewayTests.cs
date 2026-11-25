using System.Net;
using OpenFinance.Coletor.Ferramentas.Comandos;

namespace OpenFinance.Coletor.Testes.Unidade.Ferramentas;

/// <summary>T050: o comando <c>gateway carga</c> alterna as chamadas e mede as duas sequências.</summary>
public sealed class CargaDoGatewayTests
{
    [Fact]
    public async Task Alterna_proxy_e_gateway_conta_os_erros_e_imprime_o_acrescimo()
    {
        var handler = new Contador();
        using var cliente = new HttpClient(handler);
        var saida = new StringWriter();
        var carga = new OpcoesDaCargaDoGateway
        {
            ChamadasPorSegundo = 40,
            Duracao = TimeSpan.FromSeconds(1),
            Gateway = new Uri("http://gateway.teste/gateway"),
            Proxy = new Uri("http://proxy.teste/proxy/"),
            Consentimento = "c 1",
        };

        var resultado = await CargaDoGateway.RodarAsync(carga, cliente, saida, TestContext.Current.CancellationToken);

        Assert.True(resultado.Chamadas >= 20);
        Assert.True(handler.Proxy > 0 && handler.Gateway > 0);
        Assert.InRange(handler.Proxy - handler.Gateway, 0, 1);
        Assert.Equal(2, resultado.Erros);
        Assert.Contains("Acréscimo no p99", saida.ToString(), StringComparison.Ordinal);
        Assert.Equal(resultado.P99PeloGateway - resultado.P99Direto, resultado.AcrescimoNoP99);
        Assert.All(handler.Urls, u => Assert.EndsWith("/c%201/open-banking/accounts/v2/accounts", u, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Argumentos_nulos_sao_recusados()
    {
        using var cliente = new HttpClient();
        await Assert.ThrowsAsync<ArgumentNullException>(() => CargaDoGateway.RodarAsync(null!, cliente, TextWriter.Null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => CargaDoGateway.RodarAsync(new OpcoesDaCargaDoGateway(), null!, TextWriter.Null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => CargaDoGateway.RodarAsync(new OpcoesDaCargaDoGateway(), cliente, null!, CancellationToken.None));
    }

    private sealed class Contador : HttpMessageHandler
    {
        private int _gateway;
        private int _proxy;

        public System.Collections.Concurrent.ConcurrentBag<string> Urls { get; } = [];

        public int Gateway => _gateway;

        public int Proxy => _proxy;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.AbsoluteUri);
            if (request.RequestUri.Host == "gateway.teste")
            {
                if (Interlocked.Increment(ref _gateway) == 1)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
                }
            }
            else
            {
                Interlocked.Increment(ref _proxy);
                if (_proxy == 2)
                {
                    throw new HttpRequestException("queda simulada");
                }
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }
}
