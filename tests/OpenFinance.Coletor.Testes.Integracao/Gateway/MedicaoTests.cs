using System.Net;
using System.Text;
using OpenFinance.Coletor.ProxyFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>T027: cada chamada vira os eventos certos nos ingestores falsos (US2, cenários 1 a 6).</summary>
public sealed class MedicaoTests
{
    [Fact(Timeout = 60_000)]
    public async Task Dez_get_200_da_mariana_dao_dez_chamadas_no_pcm_e_dez_respostas_no_mqd()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 10; i++)
        {
            using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, $"/open-banking/accounts/v2/accounts?page={i + 1}"), ct);
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        var chamadas = await ambiente.EsperarAsync(ambiente.Pcm.Estado, 10);
        var respostas = await ambiente.EsperarAsync(ambiente.Mqd.Estado, 10);
        Assert.Equal(10, chamadas.Count);
        Assert.Equal(10, respostas.Count);
        Assert.All(chamadas, c =>
        {
            Assert.Equal("chamada.capturada", c.EventType);
            Assert.Equal("bbbbbbbb-2222-4222-8222-222222222222", c.Evento.GetProperty("serverOrgId").GetString());
            Assert.Equal("https://api.bancoestavel.exemplo", c.Evento.GetProperty("endpointUriPrefix").GetString());
            Assert.Equal(AmbienteDoGateway.Instituicao.ToString(), c.Evento.GetProperty("clientOrgId").GetString());
            Assert.Equal("4d2c9a26e101c1c186613e4aae819c0b4465d81de493bbf6ad99877924a8e769", c.Evento.GetProperty("documentHash").GetString());
            Assert.Equal("trafego", c.Evento.GetProperty("source").GetString());
        });
        Assert.Equal(Enumerable.Range(1, 10).Order(), respostas.Select(r => r.Evento.GetProperty("page").GetInt32()).Order());
    }

    [Fact(Timeout = 60_000)]
    public async Task Token_consentimentos_e_recursos_dao_chamada_capturada()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        await ambiente.Cliente.PostAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/token"), new StringContent("grant_type=client_credentials", Encoding.UTF8, "application/x-www-form-urlencoded"), ct);
        await ambiente.Cliente.PostAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/consents/v3/consents"), new StringContent("{}", Encoding.UTF8, "application/json"), ct);
        await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/resources/v3/resources"), ct);

        var chamadas = await ambiente.EsperarAsync(ambiente.Pcm.Estado, 3);
        Assert.Equal(3, chamadas.Count);
        var porCaminho = chamadas.ToDictionary(c => c.Evento.GetProperty("path").GetString()!, c => c.Evento);
        Assert.Equal("https://api.bancoestavel.exemplo/token", porCaminho["/token"].GetProperty("endpointUriPrefix").GetString());
        Assert.Equal("POST", porCaminho["/open-banking/consents/v3/consents"].GetProperty("httpMethod").GetString());
        Assert.True(porCaminho.ContainsKey("/open-banking/resources/v3/resources"));
    }

    [Fact(Timeout = 60_000)]
    public async Task Timeout_e_queda_viram_eventos_com_o_desfecho()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync(configuracao: new Dictionary<string, string?> { ["Coletor:Gateway:TimeoutDoProxy"] = "00:00:01" });
        var ct = TestContext.Current.CancellationToken;
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { AtrasoMs = 5_000 }, new PassoDoProxy { Queda = true }]);
        Assert.Equal(HttpStatusCode.GatewayTimeout, (await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct)).StatusCode);

        var chamadas = await ambiente.EsperarAsync(ambiente.Pcm.Estado, 2);
        var desfechos = chamadas.Select(c => c.Evento.GetProperty("outcome").GetString()!).Order().ToArray();
        Assert.Equal(["connection-failure", "timeout"], desfechos);
        var timeout = chamadas.Single(c => c.Evento.GetProperty("outcome").GetString() == "timeout").Evento;
        Assert.Equal(408, timeout.GetProperty("statusCode").GetInt32());
        var queda = chamadas.Single(c => c.Evento.GetProperty("outcome").GetString() == "connection-failure").Evento;
        Assert.Equal(System.Text.Json.JsonValueKind.Null, queda.GetProperty("statusCode").ValueKind);
        Assert.Empty(ambiente.Mqd.Estado.Recebidos());
    }

    [Fact(Timeout = 60_000)]
    public async Task Consentimento_desconhecido_e_respondido_e_vai_para_o_descarte()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url("c-que-nao-existe", "/open-banking/accounts/v2/accounts"), ct);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => ambiente.Logs.Registros.Any(r => r.Mensagem.Contains("contexto_incompleto", StringComparison.Ordinal))));
        await Task.Delay(500, ct);
        Assert.Empty(ambiente.Pcm.Estado.Recebidos());
        Assert.Empty(ambiente.Mqd.Estado.Recebidos());
    }
}
