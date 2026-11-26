using System.Diagnostics.Metrics;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Infra.Saude;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta.Saude;

/// <summary>
/// O ouvinte das métricas e as chaves da saúde (research R1, T010). O ouvinte é global no processo: cada teste usa
/// transmissoras e resultados próprios, para não contar medidas de outro teste.
/// </summary>
public class OuvinteDasMetricasTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 9, 0, 42, TimeSpan.Zero);
    private static readonly DateTimeOffset Minuto = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private static KeyValuePair<string, object?> Tag(string chave, string valor) => new(chave, valor);

    private static long Valor(IReadOnlyDictionary<ChaveDoMinuto, long> somas, string chave) => somas.GetValueOrDefault(new ChaveDoMinuto(Minuto, chave));

    [Fact]
    public void Cada_contador_vira_a_sua_chave_no_minuto()
    {
        var id = Guid.NewGuid().ToString("N");
        using var ouvinte = new OuvinteDasMetricas(new FakeTimeProvider(Agora));
        using var coleta = new Meter("OpenFinance.Coletor.Coleta");
        using var gateway = new Meter("OpenFinance.Coletor.Gateway");
        using var envio = new Meter("OpenFinance.Coletor.Envio");
        using var outro = new Meter("Outro.Medidor");

        coleta.CreateCounter<long>("coletor.coleta.coletas").Add(1, Tag("transmissora", id), Tag("desfecho", "sucesso"), Tag("familia", "contas"));
        coleta.CreateCounter<long>("coletor.coleta.coletas").Add(1, Tag("transmissora", id), Tag("desfecho", "timeout"));
        coleta.CreateCounter<long>("coletor.coleta.requisicoes").Add(1, Tag("transmissora", id), Tag("resultado", "429"));
        coleta.CreateCounter<long>("coletor.coleta.requisicoes").Add(2, Tag("transmissora", id), Tag("resultado", "423"));
        coleta.CreateCounter<long>("coletor.coleta.requisicoes").Add(3, Tag("transmissora", id), Tag("resultado", "529"));
        coleta.CreateCounter<long>("coletor.coleta.requisicoes").Add(9, Tag("transmissora", id), Tag("resultado", "200"));
        coleta.CreateCounter<long>("coletor.coleta.quarentenas").Add(1, Tag("transmissora", id));
        coleta.CreateCounter<long>("coletor.coleta.base_de_transacoes").Add(4, Tag("resultado", id));
        coleta.CreateCounter<long>("coletor.coleta.outra").Add(1, Tag("transmissora", id));
        gateway.CreateCounter<long>("coletor.gateway.chamadas").Add(5, Tag("resultado", id));
        gateway.CreateCounter<long>("coletor.gateway.descartes").Add(6, Tag("motivo", id));
        envio.CreateCounter<long>("coletor.envio.aceitos").Add(7, Tag("destino", id), Tag("event_type", "chamada.capturada"));
        envio.CreateCounter<long>("coletor.envio.descartes").Add(8, Tag("destino", id), Tag("motivo", "fila_cheia"));
        outro.CreateCounter<long>("coletor.envio.descartes").Add(100, Tag("destino", id), Tag("motivo", "fila_cheia"));

        var somas = ouvinte.Retirar();

        Assert.Equal(2, Valor(somas, $"coletas|{id}"));
        Assert.Equal(1, Valor(somas, $"falhas|{id}"));
        Assert.Equal((1L, 2L, 3L), (Valor(somas, $"r429|{id}"), Valor(somas, $"r423|{id}"), Valor(somas, $"r529|{id}")));
        Assert.Equal(1, Valor(somas, $"quarentenas|{id}"));
        Assert.Equal(4, Valor(somas, $"base|{id}"));
        Assert.Equal(5, Valor(somas, $"gateway|{id}"));
        Assert.Equal(6, Valor(somas, $"gateway_descarte|{id}"));
        Assert.Equal(7, Valor(somas, $"aceites|{id}"));
        Assert.Equal(8, Valor(somas, $"descartes|{id}|fila_cheia"));
        Assert.DoesNotContain(somas.Keys, k => k.Chave.Contains("200", StringComparison.Ordinal) && k.Chave.Contains(id, StringComparison.Ordinal));
        Assert.DoesNotContain(ouvinte.Retirar().Keys, k => k.Chave.Contains(id, StringComparison.Ordinal));
    }

    [Fact]
    public void Sem_etiqueta_a_chave_usa_traco_e_o_ciclo_guarda_a_hora()
    {
        var relogio = new FakeTimeProvider(Agora);
        using var ouvinte = new OuvinteDasMetricas(relogio);
        using var metricas = new MetricasDaColeta();

        metricas.Ciclo("qualquer");
        metricas.ParametroInvalido("/x", "PARAMETRO_INVALIDO");
        using var coleta = new Meter("OpenFinance.Coletor.Coleta");
        coleta.CreateCounter<long>("coletor.coleta.coletas").Add(1);
        coleta.CreateCounter<long>("coletor.coleta.requisicoes").Add(1, Tag("resultado", "429"));

        Assert.Equal(Agora, ouvinte.UltimoCicloEm);
        var somas = ouvinte.Retirar();
        Assert.True(Valor(somas, "parametros_invalidos") >= 1);
        Assert.True(Valor(somas, "coletas|-") >= 1);
        Assert.True(Valor(somas, "falhas|-") >= 1);
        Assert.True(Valor(somas, "r429|-") >= 1);
    }

    [Fact]
    public void As_somas_devolvidas_voltam_para_o_proximo_despejo()
    {
        using var ouvinte = new OuvinteDasMetricas(new FakeTimeProvider(Agora));
        var chave = new ChaveDoMinuto(Minuto, "coletas|" + Guid.NewGuid().ToString("N"));

        ouvinte.Devolver(new Dictionary<ChaveDoMinuto, long> { [chave] = 3 });
        ouvinte.Devolver(new Dictionary<ChaveDoMinuto, long> { [chave] = 2 });

        Assert.Equal(5, ouvinte.Retirar()[chave]);
        Assert.Throws<ArgumentNullException>(() => ouvinte.Devolver(null!));
    }

    [Fact]
    public void As_contagens_somadas_agrupam_por_prefixo_motivo_e_destino()
    {
        var somadas = new ContagensSomadas(new Dictionary<string, long>
        {
            ["coletas|a"] = 2,
            ["coletas|b"] = 3,
            ["coletasx|c"] = 9,
            ["descartes|ValidadorPcm|recusado_ingestor"] = 1,
            ["descartes|ValidadorMqd|recusado_ingestor"] = 2,
            ["descartes|ValidadorMqd|fila_cheia"] = 4,
            ["descartes|quebrado"] = 7,
            ["parametros_invalidos"] = 5,
        });

        Assert.Equal(5, somadas.Total("coletas"));
        Assert.Equal(5, somadas.Valor("parametros_invalidos"));
        Assert.Equal(0, somadas.Valor("nada"));
        Assert.Equal(new Dictionary<string, long> { ["recusado_ingestor"] = 3, ["fila_cheia"] = 4 }, somadas.DescartesPorMotivo());
        Assert.Equal(new Dictionary<string, long> { ["ValidadorPcm"] = 1, ["ValidadorMqd"] = 2 }, somadas.DescartesPorDestino(ChavesDaSaude.MotivosDeRecusa));
        Assert.Empty(ContagensSomadas.Vazias.Valores);
        Assert.Equal("a|b|c", ChavesDaSaude.Chave("a", "b", "c"));
        Assert.Equal("a", ChavesDaSaude.Chave("a"));
        Assert.Null(ChavesDaSaude.DaRequisicao("t", "500"));
        Assert.Equal("coletas|t", Assert.Single(ChavesDaSaude.DaColeta("t", "sucesso")));
    }
}
