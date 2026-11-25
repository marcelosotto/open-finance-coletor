extern alias ferramentas;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using ferramentas::OpenFinance.Coletor.Ferramentas.Comandos;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>
/// T051: a versão curta da carga do gateway no CI (FR-006, RNF15). O p99 sai no resultado do teste, sem
/// asserção de tempo: a meta de 10 ms é medida pela carga de 5 minutos (quickstart, SC-001).
/// </summary>
public sealed class CargaCurtaDoGatewayTests
{
    private const int ChamadasPorSegundo = 200;

    [Fact(Timeout = 120_000)]
    public async Task Quinze_segundos_a_200_chamadas_por_segundo_respondem_igual_ao_proxy_e_todo_evento_e_aceito_ou_contado()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        using var direto = new HttpClient();
        var esperado = await (await direto.GetAsync(new Uri(ambiente.Proxy.Endereco + "/" + AmbienteDoGateway.Mariana + "/open-banking/resources/v3/resources"), ct)).Content.ReadAsStringAsync(ct);
        ambiente.Proxy.Estado.Zerar();

        var tempos = await Carga(TimeSpan.FromSeconds(15), _ => ambiente.Cliente, esperado, ct);

        var chamadas = tempos.Count;
        var eventos = await ambiente.EsperarAsync(ambiente.Pcm.Estado, chamadas, TimeSpan.FromSeconds(60));
        var descartes = ambiente.Logs.Registros.Count(r => r.Evento == "Envio.Descarte");
        Assert.Equal(chamadas, eventos.Count + descartes);
        TestContext.Current.SendDiagnosticMessage(string.Create(CultureInfo.InvariantCulture, $"Gateway: {chamadas} chamadas, p99 {CargaDeEnvio.Percentil([.. tempos], 0.99):F2} ms"));
    }

    [Fact(Timeout = 120_000)]
    public async Task Duas_instancias_atendem_chamadas_alternadas_e_as_duas_medem()
    {
        await using var primeira = await AmbienteDoGateway.CriarAsync();
        await using var segunda = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;

        var tempos = await Carga(TimeSpan.FromSeconds(3), i => i % 2 == 0 ? primeira.Cliente : segunda.Cliente, esperado: null, ct);

        var metade = tempos.Count / 2;
        Assert.Equal(tempos.Count - metade, (await primeira.EsperarAsync(primeira.Pcm.Estado, tempos.Count - metade)).Count);
        Assert.Equal(metade, (await segunda.EsperarAsync(segunda.Pcm.Estado, metade)).Count);
    }

    private static async Task<ConcurrentBag<double>> Carga(TimeSpan duracao, Func<long, HttpClient> cliente, string? esperado, CancellationToken ct)
    {
        var tempos = new ConcurrentBag<double>();
        var emVoo = new List<Task>();
        long feitas = 0;
        var inicio = Stopwatch.StartNew();
        using var batida = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (inicio.Elapsed < duracao && await batida.WaitForNextTickAsync(ct))
        {
            while (feitas < (long)(inicio.Elapsed.TotalSeconds * ChamadasPorSegundo))
            {
                var alvo = cliente(feitas++);
                emVoo.Add(Task.Run(async () =>
                {
                    var antes = Stopwatch.GetTimestamp();
                    using var resposta = await alvo.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/resources/v3/resources"), ct);
                    var corpo = await resposta.Content.ReadAsStringAsync(ct);
                    Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
                    if (esperado is not null)
                    {
                        Assert.Equal(esperado, corpo);
                    }

                    tempos.Add(Stopwatch.GetElapsedTime(antes).TotalMilliseconds);
                }, ct));
            }
        }

        await Task.WhenAll(emVoo);
        return tempos;
    }
}
