using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Envio;

/// <summary>T057: métrica e alerta de todo descarte, desistência, 401 e atraso (US5, RN66, SC-005).</summary>
public sealed class MetricasEAlertasTests(ContainersFixture containers)
{
    [Theory]
    [InlineData("fila_cheia")]
    [InlineData("buffer_cheio")]
    [InlineData("recusado_ingestor")]
    [InlineData("lote_invalido")]
    [InlineData("evento_grande_demais")]
    [InlineData("envio_falhou")]
    public async Task Cada_motivo_soma_1_na_metrica_e_gera_o_alerta(string motivo)
    {
        using var medidas = new Medidas();
        await using var ambiente = await AmbienteDeEnvio.CriarAsync(
            o =>
            {
                o.LimiteDaFila = motivo == "fila_cheia" ? 1 : 10_000;
                o.LimiteDoBufferDuravel = 1;
                o.LimiteRigidoDoBufferDuravel = 1;
            },
            conexaoDoMongo: motivo == "buffer_cheio" ? containers.ConexaoDoMongo : null,
            medidores: medidas.Fabrica);
        var pcm = ambiente.Pcm.Estado;
        switch (motivo)
        {
            case "recusado_ingestor":
                pcm.Programar([new PassoDoRoteiro { Status = 202, Rejected = [new Recusa(0, "campo inválido")] }]);
                break;
            case "lote_invalido":
                pcm.Programar([new PassoDoRoteiro { Status = 400 }]);
                break;
            case "evento_grande_demais":
                pcm.Programar([new PassoDoRoteiro { Status = 413 }]);
                break;
            case "envio_falhou":
                pcm.Programar([new PassoDoRoteiro { Status = 503, Vezes = 1_000 }]);
                break;
        }

        var enfileirados = motivo is "fila_cheia" or "buffer_cheio" ? 2 : 1;
        for (var i = 0; i < enfileirados; i++)
        {
            await ambiente.Envio.GravarAsync(Exemplos.Chamada(), TestContext.Current.CancellationToken);
        }

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(16), passo: TimeSpan.FromSeconds(10));

        Assert.Equal(1, medidas.Soma("coletor.envio.descartes", ("destino", "ValidadorPcm"), ("motivo", motivo)));
        Assert.Contains(ambiente.Logs.Registros, r => r.Evento is "Envio.Descarte" or "Envio.Desistencia" && r.Mensagem.Contains(motivo == "envio_falhou" ? "desistido" : motivo, StringComparison.Ordinal));
        var aceitos = medidas.Soma("coletor.envio.aceitos");
        var descartados = medidas.Soma("coletor.envio.descartes");
        Assert.Equal(enfileirados, aceitos + descartados);
    }

    [Fact]
    public async Task Credencial_recusada_e_desistencia_sao_alertas_criticos()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 401, Vezes = 1_000 }]);
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(16), passo: TimeSpan.FromSeconds(30));

        Assert.Contains(ambiente.Logs.Registros, r => r.Evento == "Envio.CredencialRecusada" && r.Nivel == LogLevel.Critical);
        Assert.Contains(ambiente.Logs.Registros, r => r.Evento == "Envio.Desistencia" && r.Nivel == LogLevel.Critical);
        Assert.InRange(ambiente.Pcm.Estado.Tentativas().Count, 3, 4);
    }

    [Fact]
    public async Task O_atraso_e_medido_do_produced_at_ao_aceite_e_o_buffer_e_observado()
    {
        using var medidas = new Medidas();
        await using var ambiente = await AmbienteDeEnvio.CriarAsync(medidores: medidas.Fabrica);
        ambiente.Envio.TentarEnfileirar(Exemplos.Resposta());

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(3));

        var atraso = Assert.Single(medidas.Valores("coletor.envio.atraso"));
        Assert.InRange(atraso, 0.5, 5);
        Assert.Equal(1, medidas.Soma("coletor.envio.aceitos", ("destino", "ValidadorMqd"), ("event_type", "resposta.capturada")));
        Assert.True(medidas.Soma("coletor.envio.tentativas", ("resultado", "202")) >= 1);
        medidas.ObservarAgora();
        Assert.Contains("coletor.envio.buffer", medidas.Nomes);
    }
}
