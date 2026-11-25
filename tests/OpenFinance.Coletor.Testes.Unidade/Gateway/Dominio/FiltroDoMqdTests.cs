using OpenFinance.Coletor.Captura.Gateway.Dominio;

namespace OpenFinance.Coletor.Testes.Unidade.Gateway.Dominio;

/// <summary>T045: o filtro do MQD (RN74, RN74a) e os cabeçalhos de salto.</summary>
public sealed class FiltroDoMqdTests
{
    private static readonly OpcoesDoFiltroMqd Padrao = new();

    [Theory]
    [InlineData("GET", 200, 10, true, true)]
    [InlineData("get", 299, 10, true, true)]
    [InlineData("POST", 201, 10, true, false)]
    [InlineData("GET", 404, 10, true, false)]
    [InlineData("GET", 200, 10, false, false)]
    [InlineData("GET", 200, 0, true, false)]
    [InlineData("GET", 199, 10, true, false)]
    [InlineData("GET", 300, 10, true, false)]
    public void Padrao_aprova_so_get_2xx_com_corpo_e_endpoint_conhecido(string metodo, int status, long bytes, bool conhecido, bool esperado) =>
        Assert.Equal(esperado, FiltroDoMqd.Passa(Padrao, metodo, status, bytes, conhecido));

    [Fact]
    public void Sem_status_nao_passa() => Assert.False(FiltroDoMqd.Passa(Padrao, "GET", null, 10, true));

    [Fact]
    public void A_configuracao_muda_o_filtro()
    {
        var aberto = new OpcoesDoFiltroMqd { Metodos = ["GET", "POST"], StatusDe = 200, StatusAte = 404, ExigirCorpo = false, ExigirEndpointConhecido = false, Versao = "v2" };
        Assert.True(FiltroDoMqd.Passa(aberto, "POST", 404, 0, false));
        Assert.True(FiltroDoMqd.GuardarCorpo(aberto, "post", 201));
        Assert.False(FiltroDoMqd.GuardarCorpo(aberto, "PUT", 201));
        Assert.Equal("v2", aberto.Versao);
        Assert.Equal("padrao", Padrao.Versao);
    }

    [Fact]
    public void Filtro_nulo_e_recusado()
    {
        Assert.Throws<ArgumentNullException>(() => FiltroDoMqd.Passa(null!, "GET", 200, 1, true));
        Assert.Throws<ArgumentNullException>(() => FiltroDoMqd.GuardarCorpo(null!, "GET", 200));
    }

    [Theory]
    [InlineData("Connection", true, false)]
    [InlineData("keep-alive", true, false)]
    [InlineData("Proxy-Connection", true, false)]
    [InlineData("TE", true, false)]
    [InlineData("Trailer", true, false)]
    [InlineData("transfer-encoding", true, false)]
    [InlineData("Upgrade", true, false)]
    [InlineData("Host", false, false)]
    [InlineData("Authorization", false, true)]
    [InlineData("x-fapi-interaction-id", false, true)]
    public void Cabecalhos_de_salto_e_host_nao_passam(string nome, bool deSalto, bool passa)
    {
        Assert.Equal(deSalto, CabecalhosDeSalto.EhDeSalto(nome));
        Assert.Equal(passa, CabecalhosDeSalto.PassaAoProxy(nome));
    }
}
