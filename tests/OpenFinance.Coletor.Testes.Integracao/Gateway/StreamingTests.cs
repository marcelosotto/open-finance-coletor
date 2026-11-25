using System.Diagnostics;
using System.Text;
using OpenFinance.Coletor.ProxyFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>T018: a resposta passa conforme chega, e a desistência do sistema não para a medição (G6).</summary>
public sealed class StreamingTests
{
    private static readonly string Corpo = "{\"data\":[" + string.Join(',', Enumerable.Range(0, 2000).Select(i => $"{{\"accountId\":\"a-{i}\"}}")) + "],\"links\":{\"self\":\"https://x.exemplo\"},\"meta\":{\"totalRecords\":2000}}";

    [Fact(Timeout = 60_000)]
    public async Task O_primeiro_bloco_chega_antes_de_o_proxy_mandar_o_ultimo()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = Corpo, Blocos = 5, IntervaloEntreBlocosMs = 1_000 }]);

        var relogio = Stopwatch.StartNew();
        using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), HttpCompletionOption.ResponseHeadersRead, ct);
        await using var corpo = await resposta.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[Encoding.UTF8.GetByteCount(Corpo)];
        var lidos = await corpo.ReadAsync(buffer, ct);
        var primeiro = relogio.Elapsed;

        Assert.InRange(lidos, 1, buffer.Length - 1);
        Assert.True(primeiro < TimeSpan.FromSeconds(3), $"o primeiro bloco levou {primeiro}: o gateway esperou o corpo inteiro?");
        var total = lidos;
        while (await corpo.ReadAsync(buffer.AsMemory(total), ct) is var n and > 0)
        {
            total += n;
        }

        Assert.Equal(Corpo, Encoding.UTF8.GetString(buffer, 0, total));
    }

    [Fact(Timeout = 60_000)]
    public async Task O_sistema_que_desiste_no_meio_nao_interrompe_a_medicao()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = Corpo, Blocos = 4, IntervaloEntreBlocosMs = 300 }]);

        using (var desistencia = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), HttpCompletionOption.ResponseHeadersRead, desistencia.Token);
            var corpo = await resposta.Content.ReadAsStreamAsync(ct);
            Assert.True(await corpo.ReadAsync(new byte[16], ct) > 0);
            await desistencia.CancelAsync();
            resposta.Dispose();
        }

        var chamada = Assert.Single(await ambiente.EsperarAsync(ambiente.Pcm.Estado, 1)).Evento;
        Assert.Equal("response", chamada.GetProperty("outcome").GetString());
        Assert.Equal(Encoding.UTF8.GetByteCount(Corpo), chamada.GetProperty("responseBytes").GetInt64());
        var resposta2 = Assert.Single(await ambiente.EsperarAsync(ambiente.Mqd.Estado, 1)).Evento;
        Assert.Equal(2000, resposta2.GetProperty("body").GetProperty("data").GetArrayLength());
    }
}
