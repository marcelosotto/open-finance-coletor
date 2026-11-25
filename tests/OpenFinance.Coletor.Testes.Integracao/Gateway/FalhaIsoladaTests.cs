using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>
/// T035: uma falha da medição nunca muda a chamada (US3, cenários 1 a 4; G2, G3). Cada teste tem 30 s: se
/// uma chamada esperasse a medição, ele travaria.
/// </summary>
public sealed class FalhaIsoladaTests
{
    [Fact(Timeout = 30_000)]
    public async Task Falha_no_processamento_vira_log_e_a_resposta_nao_muda()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync(servicos: s => Trocar(s, new RegistroQueLanca()));
        var ct = TestContext.Current.CancellationToken;
        using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Contains(AmbienteDoGateway.Mariana, await resposta.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => ambiente.Logs.Registros.Any(r => r.Evento == "Gateway.FalhaNaMedicao")));
        Assert.DoesNotContain(ambiente.Logs.Registros, r => r.Evento == "Gateway.FalhaNaMedicao" && r.Mensagem.Contains("segredo", StringComparison.Ordinal));
    }

    [Fact(Timeout = 30_000)]
    public async Task Com_a_fila_cheia_e_o_registro_travado_as_respostas_nao_mudam()
    {
        var travado = new RegistroTravado();
        await using var ambiente = await AmbienteDoGateway.CriarAsync(
            servicos: s => Trocar(s, travado),
            configuracao: new Dictionary<string, string?> { ["Coletor:Gateway:LimiteDaFila"] = "1" });
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 5; i++)
        {
            using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct);
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => ambiente.Logs.Registros.Any(r => r.Evento == "Envio.Descarte" && r.Mensagem.Contains("fila_cheia", StringComparison.Ordinal))));
        travado.Soltar();
    }

    [Fact(Timeout = 30_000)]
    public async Task Com_os_ingestores_fora_cem_chamadas_respondem_normalmente()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync(configuracao: new Dictionary<string, string?>
        {
            ["Coletor:Envio:Destinos:ValidadorMqd:Url"] = "http://127.0.0.1:1",
            ["Coletor:Envio:Destinos:ValidadorPcm:Url"] = "http://127.0.0.1:1",
        });
        var ct = TestContext.Current.CancellationToken;
        var chamadas = Enumerable.Range(0, 100).Select(async _ =>
        {
            using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct);
            return resposta.StatusCode;
        });
        Assert.All(await Task.WhenAll(chamadas), s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(100, ambiente.Proxy.Estado.Recebidos().Count);
    }

    private static void Trocar(IServiceCollection servicos, IRegistroDeConsentimentos registro)
    {
        servicos.RemoveAll<IRegistroDeConsentimentos>();
        servicos.AddSingleton(registro);
    }

    private sealed class RegistroQueLanca : IRegistroDeConsentimentos
    {
        public ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("falha provocada com segredo");
    }

    private sealed class RegistroTravado : IRegistroDeConsentimentos
    {
        private readonly TaskCompletionSource _solto = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Soltar() => _solto.TrySetResult();

        public async ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken)
        {
            await _solto.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
    }
}
