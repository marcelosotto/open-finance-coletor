using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using OpenFinance.Coletor.ProxyFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>T039: nenhum token, documento nem conta em claro em nenhuma saída (US4; SC-004, RNF08).</summary>
public sealed class PrivacidadeTests
{
    private const string Token = "token-secreto-de-teste-0123";
    private const string Cookie = "sessao=cookie-secreto-de-teste";
    private const string ClientSecret = "client-secret-de-teste-4567";
    private const string ClientAssertion = "eyJhbGciOiJQUzI1NiJ9.assercao-de-teste.assinatura";
    private const string HashDaConta1 = "dc5b4aa08b2faa5aa3f0d6b20a276db64723a73e19c96a64761055acb557a766";

    private static readonly string[] Proibidos =
    [
        Token, "cookie-secreto-de-teste", ClientSecret, "assercao-de-teste",
        "900.123.456-78", "90012345678", "0094088392", "94088392", "0011223344",
    ];

    [Fact(Timeout = 60_000)]
    public async Task Credenciais_chegam_ao_proxy_e_nao_aparecem_em_evento_log_nem_trace()
    {
        var atividades = new ConcurrentQueue<Activity>();
        using var ouvinte = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = atividades.Enqueue,
        };
        ActivitySource.AddActivityListener(ouvinte);

        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        var lista = """
            {"data":[{"accountId":"acc-1","compeCode":"001","branchCode":"6272","number":"0094088392","checkDigit":"4","type":"CONTA_DEPOSITO_A_VISTA"}],
             "links":{"self":"https://api.bancoestavel.exemplo/open-banking/accounts/v2/accounts"},"meta":{"totalRecords":1,"totalPages":1}}
            """;
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = "{\"access_token\":\"x\"}" }]);

        using (var token = new HttpRequestMessage(HttpMethod.Post, AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/token"))
        {
            Content = new StringContent($"grant_type=client_credentials&client_secret={ClientSecret}&client_assertion={ClientAssertion}", Encoding.UTF8, "application/x-www-form-urlencoded"),
        })
        {
            token.Headers.TryAddWithoutValidation("Cookie", Cookie);
            await ambiente.Cliente.SendAsync(token, ct);
        }

        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = lista }]);
        using (var contas = new HttpRequestMessage(HttpMethod.Get, AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts")))
        {
            contas.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            contas.Headers.TryAddWithoutValidation("Cookie", Cookie);
            await ambiente.Cliente.SendAsync(contas, ct);
        }

        var corpoDaSaida = """{"data":[],"links":{"self":"https://x.exemplo"},"meta":{"totalRecords":0,"totalPages":0}}""";
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = corpoDaSaida }]);
        using (var transacoes = new HttpRequestMessage(HttpMethod.Get, AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts/acc-1/transactions")))
        {
            transacoes.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            await ambiente.Cliente.SendAsync(transacoes, ct);
        }

        var recebidos = ambiente.Proxy.Estado.Recebidos();
        Assert.Contains(ClientSecret, recebidos[0].Corpo, StringComparison.Ordinal);
        Assert.Contains(ClientAssertion, recebidos[0].Corpo, StringComparison.Ordinal);
        Assert.Equal(Cookie, recebidos[0].Cabecalhos["Cookie"]);
        Assert.Equal("Bearer " + Token, recebidos[1].Cabecalhos["Authorization"]);

        var pcm = await ambiente.EsperarAsync(ambiente.Pcm.Estado, 3);
        var mqd = await ambiente.EsperarAsync(ambiente.Mqd.Estado, 2);
        Assert.Equal(3, pcm.Count);
        var saidas = new List<string>();
        saidas.AddRange(pcm.Select(e => e.Evento.GetRawText()));
        // O corpo da lista de contas vai inteiro ao MQD, que valida a resposta do banco (RN60): é a única saída
        // em que o número da conta pode aparecer, e só nesse evento.
        saidas.AddRange(mqd.Where(e => e.Evento.GetProperty("endpoint").GetString() != "/open-banking/accounts/v2/accounts").Select(e => e.Evento.GetRawText()));
        saidas.AddRange(ambiente.Logs.Registros.Select(r => r.Mensagem));
        foreach (var atividade in atividades)
        {
            saidas.Add(atividade.DisplayName);
            saidas.AddRange(atividade.TagObjects.Select(t => $"{t.Key}={t.Value}"));
        }

        foreach (var proibido in Proibidos)
        {
            Assert.DoesNotContain(saidas, s => s.Contains(proibido, StringComparison.Ordinal));
        }

        var transacao = pcm.Single(e => e.Evento.GetProperty("path").GetString()!.EndsWith("/transactions", StringComparison.Ordinal)).Evento;
        Assert.Equal(HashDaConta1, transacao.GetProperty("accountHash").GetString());
        Assert.Equal("local-1", transacao.GetProperty("hmacKeyVersion").GetString());
    }
}
