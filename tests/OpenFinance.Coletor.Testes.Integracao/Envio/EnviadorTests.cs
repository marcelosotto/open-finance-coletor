using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Envio;

/// <summary>T033: o enviador contra os dois falsos, com o buffer em memória e o relógio falso (US2).</summary>
public sealed class EnviadorTests
{
    private static readonly TimeSpan UmSegundo = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task Cada_tipo_vai_so_ao_seu_destino_e_passa_no_esquema()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        Assert.True(ambiente.Envio.TentarEnfileirar(Exemplos.Chamada()));
        Assert.True(ambiente.Envio.TentarEnfileirar(Exemplos.Resposta()));
        Assert.True(ambiente.Envio.TentarEnfileirar(Exemplos.Paginacao("c-1")));

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(3));

        Assert.Equal([TiposDeEvento.ChamadaCapturada], ambiente.Pcm.Estado.Recebidos().Select(r => r.EventType).ToArray());
        Assert.Equal(
            [TiposDeEvento.PaginacaoConcluida, TiposDeEvento.RespostaCapturada],
            ambiente.Mqd.Estado.Recebidos().Select(r => r.EventType).Order(StringComparer.Ordinal).ToArray());
        Assert.All(ambiente.Mqd.Estado.Tentativas().Concat(ambiente.Pcm.Estado.Tentativas()), t => Assert.Equal(202, t.Status));
        Assert.Equal(0, await ambiente.Buffer.TamanhoAsync(Destino.ValidadorMqd, CancellationToken.None));
    }

    [Fact]
    public async Task Todo_evento_leva_o_ambiente_e_o_produtor()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync(o => o.Ambiente = "hml");
        var identidade = ambiente.Envio.Identidade;
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada() with { Environment = identidade.Environment, Producer = identidade.Producer });

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));

        var recebido = Assert.Single(ambiente.Pcm.Estado.Recebidos()).Evento;
        Assert.Equal("hml", recebido.GetProperty("environment").GetString());
        Assert.Matches("^coletor/[^/]+/.+$", recebido.GetProperty("producer").GetString());
    }

    [Theory]
    [InlineData(503, null)]
    [InlineData(500, null)]
    [InlineData(404, "resposta não esperada")]
    [InlineData(0, "falha de rede")]
    public async Task Falha_transitoria_ou_nao_esperada_e_repetida_e_logada(int status, string? erro)
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Mqd.Estado.Programar([status == 0 ? new PassoDoRoteiro { Queda = true } : new PassoDoRoteiro { Status = status }]);
        ambiente.Envio.TentarEnfileirar(Exemplos.Resposta());

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(10));

        Assert.Single(ambiente.Mqd.Estado.Recebidos());
        Assert.Equal(2, ambiente.Mqd.Estado.Tentativas().Count);
        if (erro is not null)
        {
            Assert.Contains(ambiente.Logs.Registros, r => r.Evento == "Envio.RespostaNaoEsperada" && r.Mensagem.Contains(erro, StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains(ambiente.Logs.Registros, r => r.Evento == "Envio.Repeticao");
        }
    }

    [Fact]
    public async Task Fora_do_ar_por_15_minutos_desiste_com_envio_falhou_e_menos_de_30_tentativas()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 503, Vezes = 1_000 }]);
        ambiente.Envio.TentarEnfileirar(Exemplos.Resposta(correlationId: "c-1"));

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromMinutes(16), passo: TimeSpan.FromSeconds(5));

        Assert.Empty(ambiente.Mqd.Estado.Recebidos());
        Assert.InRange(ambiente.Mqd.Estado.Tentativas().Count, 2, 29);
        Assert.Equal(0, await ambiente.Buffer.TamanhoAsync(Destino.ValidadorMqd, CancellationToken.None));
        var desistencia = Assert.Single(ambiente.Logs.Registros, r => r.Evento == "Envio.Desistencia");
        Assert.Equal(LogLevel.Critical, desistencia.Nivel);
        Assert.Contains("c-1", desistencia.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Aceite_parcial_de_500_com_2_recusados()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 202, Rejected = [new Recusa(10, "a"), new Recusa(20, "b")] }]);
        for (var i = 0; i < 500; i++)
        {
            ambiente.Envio.TentarEnfileirar(Exemplos.Resposta());
        }

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(3));

        Assert.Equal(498, ambiente.Mqd.Estado.Recebidos().Count);
        Assert.Single(ambiente.Mqd.Estado.Tentativas());
        Assert.Equal(0, await ambiente.Buffer.TamanhoAsync(Destino.ValidadorMqd, CancellationToken.None));
        Assert.Equal(2, ambiente.Logs.Registros.Count(r => r.Evento == "Envio.Descarte" && r.Mensagem.Contains("recusado_ingestor", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Quatrocentos_com_lista_e_parcial_e_sem_lista_descarta_o_lote()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 400, Rejected = [new Recusa(0, "x")] }, new PassoDoRoteiro { Status = 400 }]);
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
        Assert.Single(ambiente.Pcm.Estado.Recebidos());

        for (var i = 0; i < 100; i++)
        {
            ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        }

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
        Assert.Single(ambiente.Pcm.Estado.Recebidos());
        Assert.Equal(2, ambiente.Pcm.Estado.Tentativas().Count);
        Assert.Contains(ambiente.Logs.Registros, r => r.Evento == "Envio.Descarte" && r.Mensagem.Contains("100", StringComparison.Ordinal) && r.Mensagem.Contains("lote_invalido", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Credencial_recusada_pausa_o_pcm_testa_em_5_minutos_e_nao_segura_o_mqd()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 401 }]);
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        ambiente.Envio.TentarEnfileirar(Exemplos.Resposta());

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
        Assert.Equal(SituacaoDoDestino.Pausado401, ambiente.Enviador.Situacao(Destino.ValidadorPcm));
        Assert.Equal(1, await ambiente.Buffer.TamanhoAsync(Destino.ValidadorPcm, CancellationToken.None));
        Assert.Contains(ambiente.Logs.Registros, r => r.Evento == "Envio.CredencialRecusada" && r.Nivel == LogLevel.Critical);

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(3));
        Assert.Single(ambiente.Mqd.Estado.Recebidos());

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(4));
        Assert.Single(ambiente.Pcm.Estado.Tentativas());
        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(2));
        Assert.Single(ambiente.Pcm.Estado.Recebidos());
        Assert.Equal(SituacaoDoDestino.Ativo, ambiente.Enviador.Situacao(Destino.ValidadorPcm));
    }

    [Fact]
    public async Task Quatrocentos_e_treze_divide_e_um_sozinho_vai_para_o_descarte()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 413 }]);
        for (var i = 0; i < 1_000; i++)
        {
            ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        }

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
        Assert.Equal([1_000, 500, 500], ambiente.Pcm.Estado.Tentativas().Select(t => t.Eventos).ToArray());
        Assert.Equal(1_000, ambiente.Pcm.Estado.Recebidos().Count);

        ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 413 }]);
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
        Assert.Contains(ambiente.Logs.Registros, r => r.Evento == "Envio.Descarte" && r.Mensagem.Contains("evento_grande_demais", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Retry_after_10_segura_so_o_mqd()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 429, RetryAfter = "10" }]);
        ambiente.Envio.TentarEnfileirar(Exemplos.Resposta());
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(9), passo: TimeSpan.FromSeconds(1));
        Assert.Single(ambiente.Mqd.Estado.Tentativas());
        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(2));
        Assert.Single(ambiente.Pcm.Estado.Recebidos());

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(3));
        var tentativas = ambiente.Mqd.Estado.Tentativas();
        Assert.Equal(2, tentativas.Count);
        Assert.True(tentativas[1].Em - tentativas[0].Em >= TimeSpan.Zero);
        Assert.Single(ambiente.Mqd.Estado.Recebidos());
    }

    [Fact]
    public async Task As_paginas_chegam_em_ordem_mesmo_com_a_pagina_2_repetida()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 202 }, new PassoDoRoteiro { Status = 503 }]);
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            ambiente.Envio.TentarEnfileirar(Exemplos.Resposta(correlationId: "c-ordem", page: pagina));
        }

        ambiente.Envio.TentarEnfileirar(Exemplos.Paginacao("c-ordem"));

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(30));

        var recebidos = ambiente.Mqd.Estado.Recebidos();
        Assert.Equal([1, 2, 3], recebidos.Where(r => r.EventType == TiposDeEvento.RespostaCapturada).Select(r => r.Page!.Value).ToArray());
        Assert.Equal(TiposDeEvento.PaginacaoConcluida, recebidos[^1].EventType);
        Assert.Equal(5, ambiente.Mqd.Estado.Tentativas().Count);
    }

    [Fact]
    public async Task O_reenvio_tem_o_mesmo_event_id()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync();
        ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 202, AtrasoMs = 0, Rejected = null }]);
        ambiente.Mqd.Estado.Zerar();
        ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Queda = true }]);
        var evento = Exemplos.Resposta(captureId: Guid.NewGuid());
        ambiente.Envio.TentarEnfileirar(evento);

        await ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(10));

        Assert.Equal(evento.EventId.ToString("D"), Assert.Single(ambiente.Mqd.Estado.Recebidos()).EventId);
        Assert.Equal(2, ambiente.Mqd.Estado.Tentativas().Count);
    }

    [Fact]
    public async Task Sem_url_o_destino_fica_sem_url_e_os_eventos_desistem_no_prazo()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync(o => o.Destinos.ValidadorPcm.Url = null);
        ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        Assert.Equal(SituacaoDoDestino.SemUrl, ambiente.Enviador.Situacao(Destino.ValidadorPcm));
        Assert.False(await ambiente.UmaVoltaAsync(Destino.ValidadorPcm));

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(16), passo: TimeSpan.FromMinutes(1));
        Assert.Equal(0, await ambiente.Buffer.TamanhoAsync(Destino.ValidadorPcm, CancellationToken.None));
    }
}
