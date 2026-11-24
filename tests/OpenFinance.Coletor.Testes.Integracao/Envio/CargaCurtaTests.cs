extern alias ferramentas;
using System.Diagnostics.Metrics;
using ferramentas::OpenFinance.Coletor.Ferramentas.Comandos;
using Microsoft.Extensions.DependencyInjection;
using OpenFinance.Coletor.IngestorFalso;

namespace OpenFinance.Coletor.Testes.Integracao.Envio;

/// <summary>
/// T066: a versão curta da carga no CI (SC-003, SC-004). A carga de 10 minutos roda à mão
/// (quickstart, passo 6).
/// </summary>
public sealed class CargaCurtaTests
{
    [Fact]
    public async Task Mil_eventos_por_segundo_com_o_mqd_fora_10_s_mantem_o_p99_e_nao_descarta()
    {
        await using var mqd = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd" }, TestContext.Current.CancellationToken);
        await using var pcm = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm" }, TestContext.Current.CancellationToken);
        using var servicos = new ServiceCollection().AddMetrics().BuildServiceProvider();
        using var saida = new StringWriter();

        var resultado = await CargaDeEnvio.RodarAsync(
            new OpcoesDeCarga
            {
                EventosPorSegundo = 1_000,
                Duracao = TimeSpan.FromSeconds(20),
                Mqd = mqd.Endereco,
                Pcm = pcm.Endereco,
                Parar = "mqd",
                PararPor = TimeSpan.FromSeconds(10),
                Escoamento = TimeSpan.FromSeconds(90),
            },
            saida,
            servicos.GetRequiredService<IMeterFactory>(),
            TestContext.Current.CancellationToken);

        Assert.InRange(resultado.Enfileirados, 18_000, 21_000);
        Assert.Empty(resultado.DescartesPorMotivo);
        Assert.Equal(resultado.Enfileirados, resultado.AceitosPorDestino.Values.Sum());
        Assert.True(resultado.AtrasoPorDestino["ValidadorPcm"].P99 <= 60, saida.ToString());
        Assert.True(resultado.AtrasoPorDestino["ValidadorMqd"].P99 <= 60, saida.ToString());
        Assert.Contains("Enfileirar: p99", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void O_percentil_usa_o_valor_de_ordem_mais_alta()
    {
        Assert.Equal(0, CargaDeEnvio.Percentil([], 0.99));
        Assert.Equal(99, CargaDeEnvio.Percentil([.. Enumerable.Range(1, 100).Select(i => (double)i)], 0.99));
        Assert.Equal(50, CargaDeEnvio.Percentil([.. Enumerable.Range(1, 100).Select(i => (double)i)], 0.5));
    }
}
