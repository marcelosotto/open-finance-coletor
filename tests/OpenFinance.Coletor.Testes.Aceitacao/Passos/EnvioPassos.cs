using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Infra.Envio;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Passos de envio-aos-ingestores.feature (UC09, RN61 a RN66, RN64a), com o relógio falso.</summary>
[Binding]
public sealed class EnvioPassos(ContextoDoEnvio contexto)
{
    private const string Paginacao = "c-aceitacao";
    private Evento? _evento;
    private string? _banco;
    private int _tentativasAntes;
    private bool _ficouNoBuffer;

    private AmbienteDeEnvio Ambiente => contexto.Exigir();

    // RN61 — o mesmo eventId no reenvio.
    [Given("^que o evento da página 2 foi enviado e o aceite se perdeu$")]
    public async Task DadoAceitePerdido()
    {
        await Montar();
        Ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Queda = true }]);
        _evento = Exemplos.Resposta(correlationId: Paginacao, page: 2);
        Ambiente.Envio.TentarEnfileirar(_evento);
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(1.5));
        Assert.Single(Ambiente.Mqd.Estado.Tentativas());
    }

    [When("^a biblioteca reenvia o evento$")]
    public Task QuandoReenvia() => Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(10));

    [Then("^o \"eventId\" deve ser igual ao do primeiro envio$")]
    public void EntaoMesmoEventId() =>
        Assert.Equal(_evento!.EventId.ToString("D"), Assert.Single(Ambiente.Mqd.Estado.Recebidos()).EventId);

    // RN62 — o evento só sai do buffer depois do aceite.
    [Given("^um evento no buffer$")]
    public async Task DadoUmEventoNoBuffer()
    {
        await Montar();
        Ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
    }

    [When("^o ingestor responde com falha$")]
    public async Task QuandoRespondeComFalha()
    {
        Ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 503, Vezes = 1_000 }]);
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(30));
    }

    [Then("^o evento deve continuar no buffer$")]
    public async Task EntaoContinuaNoBuffer() => Assert.Equal(1, await Tamanho(Destino.ValidadorPcm));

    // RN62, RNF04 — a queda da instância não perde eventos.
    [Given("^(\\d+) eventos da coleta ativa gravados no buffer durável$")]
    public async Task DadoEventosNoDuravel(int quantidade)
    {
        await Montar(duravel: true);
        for (var i = 0; i < quantidade; i++)
        {
            Assert.True(await Ambiente.Envio.GravarAsync(Exemplos.Chamada(correlationId: $"c-{i}"), CancellationToken.None));
        }
    }

    [When("^a instância cai antes de enviar$")]
    public async Task QuandoAInstanciaCai()
    {
        await Ambiente.DisposeAsync();
        contexto.Ambiente = await AmbienteDeEnvio.CriarAsync(conexaoDoMongo: await MongoDaAceitacao.ConexaoAsync(), bancoDoMongo: _banco);
    }

    [Then("^os (\\d+) eventos devem ser enviados depois$")]
    public async Task EntaoEnviadosDepois(int quantidade)
    {
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(10));
        Assert.Equal(quantidade, Ambiente.Pcm.Estado.Recebidos().Select(r => r.EventId).Distinct().Count());
    }

    // RN63 — aceite parcial e 400 com a lista.
    [Given("^um lote de (\\d+) eventos$")]
    public async Task DadoUmLote(int quantidade)
    {
        await Montar();
        Enfileirar(quantidade);
    }

    [When("^o ingestor recusa (\\d+) por validação$")]
    public Task QuandoRecusa(int quantidade) => ResponderComRecusas(202, quantidade);

    [When("^o ingestor do Validador PCM responde 400 com (\\d+) eventos recusados por posição$")]
    public Task QuandoQuatrocentosComLista(int quantidade) => ResponderComRecusas(400, quantidade);

    [Then("^os (\\d+) aceitos devem sair do buffer$")]
    public async Task EntaoAceitosSaem(int quantidade)
    {
        Assert.Equal(quantidade, Ambiente.Pcm.Estado.Recebidos().Count);
        Assert.Equal(0, await Tamanho(Destino.ValidadorPcm));
    }

    [Then("^os (\\d+) recusados devem ir para o descarte com o motivo, sem nova tentativa$")]
    public void EntaoRecusadosComMotivo(int quantidade) => ConferirRecusados(quantidade, "recusado_ingestor");

    [Then("^só os (\\d+) recusados devem ir para o descarte, com o motivo \"([^\"]*)\"$")]
    public void EntaoSoOsRecusados(int quantidade, string motivo) => ConferirRecusados(quantidade, motivo);

    [Then("^deve sair um alerta$")]
    public void EntaoAlerta() => Assert.Contains(Ambiente.Logs.Registros, r => r.Evento == "Envio.Descarte" && r.Nivel >= LogLevel.Error);

    // RN63 — falha transitória e resposta não esperada.
    [When("^o ingestor responde (503 sem \"Retry-After\"|500|falha de rede|404|403)$")]
    public async Task QuandoFalhaTransitoria(string falha)
    {
        await Montar();
        PassoDoRoteiro passo = falha switch
        {
            "falha de rede" => new PassoDoRoteiro { Queda = true },
            "500" => new PassoDoRoteiro { Status = 500 },
            "404" => new PassoDoRoteiro { Status = 404 },
            "403" => new PassoDoRoteiro { Status = 403 },
            _ => new PassoDoRoteiro { Status = 503 },
        };
        Ambiente.Pcm.Estado.Programar([passo]);
        Ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(1.5));
        _ficouNoBuffer = await Tamanho(Destino.ValidadorPcm) == 1;
    }

    [Then("^a biblioteca deve logar o erro$")]
    public void EntaoLogaOErro() =>
        Assert.Contains(Ambiente.Logs.Registros, r => r.Evento is "Envio.Repeticao" or "Envio.RespostaNaoEsperada");

    [Then("^deve repetir o lote com espera exponencial a partir de 1 s, teto de 60 s e variação$")]
    public async Task EntaoRepete()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), Ambiente.Opcoes.Repeticao.Base);
        Assert.Equal(TimeSpan.FromSeconds(60), Ambiente.Opcoes.Repeticao.Teto);
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(10));
        Assert.Equal(2, Ambiente.Pcm.Estado.Tentativas().Count);
        Assert.Single(Ambiente.Pcm.Estado.Recebidos());
    }

    [Then("^o lote deve continuar no buffer até o aceite ou por no máximo 15 minutos$")]
    public void EntaoContinuaAteOAceite()
    {
        Assert.True(_ficouNoBuffer);
        Assert.Equal(TimeSpan.FromMinutes(15), Ambiente.Opcoes.Repeticao.Prazo);
    }

    // RN63, RN16 — desistência e repetição só do envio.
    [Given("^uma página da coleta ativa no buffer durável$")]
    public async Task DadoPaginaNoDuravel()
    {
        await Montar(duravel: true);
        Assert.True(await Ambiente.Envio.GravarAsync(Exemplos.Resposta(correlationId: Paginacao, page: 1), CancellationToken.None));
    }

    [Given("^o ingestor do Validador MQD fora do ar há 15 minutos$")]
    public async Task DadoForaHa15Minutos()
    {
        Ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 503, Vezes = 1_000 }]);
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromMinutes(14.5), passo: TimeSpan.FromSeconds(10));
        Assert.Equal(1, await Tamanho(Destino.ValidadorMqd));
    }

    [When("^o prazo de envio acaba$")]
    public Task QuandoOPrazoAcaba() => Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromMinutes(1), passo: TimeSpan.FromSeconds(10));

    [Then("^o evento deve sair do buffer e ir para o descarte com o motivo \"envio_falhou\"$")]
    public async Task EntaoDesistido()
    {
        Assert.Equal(0, await Tamanho(Destino.ValidadorMqd));
        var cliente = new MongoClient(await MongoDaAceitacao.ConexaoAsync());
        var descartes = await cliente.GetDatabase(_banco).GetCollection<BsonDocument>("descartes").Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
        Assert.Equal("envio_falhou", Assert.Single(descartes)["motivo"].AsString);
    }

    [Then("^deve sair um alerta crítico$")]
    public void EntaoAlertaCritico() => Assert.Contains(Ambiente.Logs.Registros, r => r.Evento == "Envio.Desistencia" && r.Nivel == LogLevel.Critical);

    [Then("^a coleta daquele fluxo deve ficar como não finalizada, sem chamar a transmissora de novo nesse momento$")]
    public async Task EntaoNaoFinalizada()
    {
        var avisos = Ambiente.Servicos.GetRequiredService<IAvisosDeDesistencia>();
        Assert.Contains(Paginacao, await avisos.LerAsync(Exemplos.Instante, CancellationToken.None));
        Assert.Equal(0, contexto.ChamadasATransmissora);
    }

    [When("^o ingestor do Validador MQD volta 5 minutos depois de cair$")]
    public async Task QuandoVoltaEm5Minutos()
    {
        Ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 503, Vezes = 1_000 }]);
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromMinutes(5), passo: TimeSpan.FromSeconds(10));
        Ambiente.Mqd.Estado.Zerar();
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromMinutes(2), passo: TimeSpan.FromSeconds(5));
    }

    [Then("^a página deve ser enviada a partir do buffer$")]
    public async Task EntaoEnviadaDoBuffer()
    {
        Assert.Single(Ambiente.Mqd.Estado.Recebidos());
        Assert.Equal(0, await Tamanho(Destino.ValidadorMqd));
    }

    [Then("^a transmissora não deve ser chamada de novo$")]
    public void EntaoTransmissoraNaoChamada() => Assert.Equal(0, contexto.ChamadasATransmissora);

    // UC09 — o lote fecha pelo que vier primeiro.
    [Given("^o lote configurado com 5000 eventos, 5 MB ou 1 s$")]
    public async Task DadoLoteConfigurado()
    {
        await Montar();
        Assert.Equal(new LimitesDoLote(5_000, 5 * 1024 * 1024), Ambiente.Opcoes.LimitesDoLote);
        Assert.Equal(TimeSpan.FromSeconds(1), Ambiente.Opcoes.Lote.MaxEspera);
    }

    [When("^o buffer junta 5000 eventos$")]
    public async Task QuandoJunta5000()
    {
        Enfileirar(5_000);
        await Ambiente.UmaVoltaAsync(Destino.ValidadorPcm);
    }

    [When("^os eventos somam 5 MB$")]
    public async Task QuandoSomam5Mb()
    {
        var corpo = Exemplos.CorpoDeTransacoes(1_100);
        for (var i = 0; i < 5; i++)
        {
            Ambiente.Envio.TentarEnfileirar(Exemplos.Resposta(corpo: corpo));
        }

        await Ambiente.UmaVoltaAsync(Destino.ValidadorMqd);
    }

    [When("^passa 1 s desde o primeiro evento do lote$")]
    public async Task QuandoPassa1s()
    {
        Enfileirar(1);
        Assert.False(await Ambiente.UmaVoltaAsync(Destino.ValidadorPcm));
        Ambiente.Relogio.Advance(TimeSpan.FromSeconds(1));
        await Ambiente.UmaVoltaAsync(Destino.ValidadorPcm);
    }

    [Then("^o lote deve ser enviado$")]
    public void EntaoLoteEnviado() =>
        Assert.NotEmpty(Ambiente.Pcm.Estado.Tentativas().Concat(Ambiente.Mqd.Estado.Tentativas()));

    // UC09, RN63 — 400 sem a lista.
    [When("^o ingestor responde 400 sem a lista de recusados a um lote de (\\d+) eventos$")]
    public async Task QuandoQuatrocentosSemLista(int quantidade)
    {
        await Montar();
        Ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 400 }]);
        Enfileirar(quantidade);
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(5));
    }

    [Then("^os (\\d+) eventos devem ir para o descarte com o motivo \"([^\"]*)\", sem nova tentativa$")]
    public void EntaoTodosDescartados(int quantidade, string motivo)
    {
        Assert.Single(Ambiente.Pcm.Estado.Tentativas());
        Assert.Empty(Ambiente.Pcm.Estado.Recebidos());
        Assert.Contains(Ambiente.Logs.Registros, r => r.Evento == "Envio.Descarte" && r.Mensagem.Contains($"{quantidade} evento", StringComparison.Ordinal) && r.Mensagem.Contains(motivo, StringComparison.Ordinal));
    }

    // UC09 — 401.
    [When("^o ingestor do Validador PCM responde 401$")]
    public async Task QuandoQuatrocentosEUm()
    {
        await Montar();
        Ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 401 }]);
        Ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        Ambiente.Envio.TentarEnfileirar(Exemplos.Resposta());
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
    }

    [Then("^os eventos devem continuar no buffer, dentro do prazo de envio$")]
    public async Task EntaoContinuamNoBuffer() => Assert.Equal(1, await Tamanho(Destino.ValidadorPcm));

    [Then("^o envio ao Validador PCM deve pausar, com alerta crítico$")]
    public void EntaoPcmPausado()
    {
        Assert.Equal(SituacaoDoDestino.Pausado401, Ambiente.Enviador.Situacao(Destino.ValidadorPcm));
        Assert.Contains(Ambiente.Logs.Registros, r => r.Evento == "Envio.CredencialRecusada" && r.Nivel == LogLevel.Critical);
    }

    [Then("^a credencial deve ser testada de novo em (\\d+) minutos$")]
    public async Task EntaoTestaDeNovo(int minutos)
    {
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(minutos - 1));
        Assert.Single(Ambiente.Pcm.Estado.Tentativas());
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(2));
        Assert.Equal(2, Ambiente.Pcm.Estado.Tentativas().Count);
    }

    [Then("^o envio ao Validador MQD deve seguir$")]
    public async Task EntaoMqdSegue()
    {
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(3));
        Assert.Single(Ambiente.Mqd.Estado.Recebidos());
    }

    // UC09 — 413.
    [When("^o ingestor responde 413 a um lote de (\\d+) eventos?$")]
    public async Task QuandoQuatrocentosETreze(int quantidade)
    {
        await Montar();
        Ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 413 }]);
        Enfileirar(quantidade);
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
    }

    [Then("^a biblioteca deve reenviar dois lotes de (\\d+) eventos$")]
    public void EntaoDoisLotes(int metade) =>
        Assert.Equal([metade * 2, metade, metade], Ambiente.Pcm.Estado.Tentativas().Select(t => t.Eventos).ToArray());

    [Then("^o evento deve ir para o descarte com o motivo \"([^\"]*)\"$")]
    public void EntaoEventoDescartado(string motivo) =>
        Assert.Contains(Ambiente.Logs.Registros, r => r.Evento == "Envio.Descarte" && r.Mensagem.Contains(motivo, StringComparison.Ordinal));

    // RN64 — ingestor cheio.
    [Given("^que o ingestor do Validador MQD responde 429 com \"Retry-After\" (\\d+)$")]
    public async Task DadoQuatrocentosEVinteENove(int segundos)
    {
        await Montar(duravel: true, ajustar: o => o.LimiteDoBufferDuravel = 2);
        Ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 429, RetryAfter = segundos.ToString(System.Globalization.CultureInfo.InvariantCulture) }]);
    }

    [Given("^o buffer durável passou do limite$")]
    public async Task DadoBufferAcimaDoLimite()
    {
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            await Ambiente.Envio.GravarAsync(Exemplos.Resposta(page: pagina), CancellationToken.None);
        }

        await Ambiente.UmaVoltaAsync(Destino.ValidadorMqd);
        _tentativasAntes = Ambiente.Mqd.Estado.Tentativas().Count;
        contexto.PausouAColeta = Ambiente.Servicos.GetRequiredService<IControleDeVazao>().PausarColeta();
    }

    [Then("^a biblioteca deve esperar (\\d+) s para enviar ao Validador MQD$")]
    public async Task EntaoEspera(int segundos)
    {
        Assert.Equal(1, _tentativasAntes);
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(segundos - 1));
        Assert.Single(Ambiente.Mqd.Estado.Tentativas());
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(3));
        Assert.Equal(2, Ambiente.Mqd.Estado.Tentativas().Count);
    }

    [Then("^deve reduzir a coleta ativa$")]
    public void EntaoReduzAColeta() => Assert.True(contexto.PausouAColeta);

    [Then("^a captura de tráfego deve continuar$")]
    public void EntaoCapturaContinua() => Assert.True(Ambiente.Envio.TentarEnfileirar(Exemplos.Chamada()));

    // RN65 — ordem das páginas.
    [Given("^uma paginação de (\\d+) páginas$")]
    public async Task DadoPaginacao(int paginas)
    {
        await Montar();
        Ambiente.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 202 }, new PassoDoRoteiro { Status = 503 }]);
        for (var pagina = 1; pagina <= paginas; pagina++)
        {
            Ambiente.Envio.TentarEnfileirar(Exemplos.Resposta(correlationId: Paginacao, page: pagina));
        }

        Ambiente.Envio.TentarEnfileirar(Exemplos.Paginacao(Paginacao, paginas));
        await Ambiente.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromSeconds(30));
    }

    [Then("^os eventos das páginas 1, 2 e 3 devem sair nessa ordem$")]
    public void EntaoEmOrdem() =>
        Assert.Equal([1, 2, 3], Ambiente.Mqd.Estado.Recebidos().Where(r => r.EventType == TiposDeEvento.RespostaCapturada).Select(r => r.Page!.Value).ToArray());

    [Then("^\"paginacao\\.concluida\" deve sair depois da página 3$")]
    public void EntaoResumoDepois() => Assert.Equal(TiposDeEvento.PaginacaoConcluida, Ambiente.Mqd.Estado.Recebidos()[^1].EventType);

    // RN66 — todo descarte é contado e alertado.
    [When("^um evento é descartado por \"([^\"]*)\"$")]
    public async Task QuandoDescartadoPor(string motivo)
    {
        contexto.Medidas = new Medidas();
        await Montar(
            duravel: motivo == "buffer_cheio",
            ajustar: o =>
            {
                o.LimiteDaFila = motivo == "fila_cheia" ? 1 : 10_000;
                o.LimiteDoBufferDuravel = 1;
                o.LimiteRigidoDoBufferDuravel = 1;
            },
            medidas: contexto.Medidas);
        var pcm = Ambiente.Pcm.Estado;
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

        var quantidade = motivo is "fila_cheia" or "buffer_cheio" ? 2 : 1;
        for (var i = 0; i < quantidade; i++)
        {
            await Ambiente.Envio.GravarAsync(Exemplos.Chamada(), CancellationToken.None);
        }

        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromMinutes(16), passo: TimeSpan.FromSeconds(10));
    }

    [Then("^a métrica de descarte com o motivo \"([^\"]*)\" deve somar 1$")]
    public void EntaoMetricaSoma1(string motivo) =>
        Assert.Equal(1, contexto.Medidas!.Soma("coletor.envio.descartes", ("motivo", motivo)));

    [Then("^deve sair um alerta em até 5 minutos$")]
    public void EntaoAlertaEm5Minutos() =>
        Assert.Contains(Ambiente.Logs.Registros, r => r.Evento is "Envio.Descarte" or "Envio.Desistencia" && r.Nivel >= LogLevel.Error);

    // RN64a, RN63 — nada fica além do prazo.
    [Given("^que um evento \"chamada\\.capturada\" está no buffer desde 15 minutos e 1 segundo atrás, sem aceite$")]
    public async Task DadoEventoAntigo()
    {
        await Montar();
        Ambiente.Envio.TentarEnfileirar(Exemplos.Chamada());
        Ambiente.Relogio.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
    }

    [When("^o Coletor avalia o buffer$")]
    public Task QuandoAvalia() => Ambiente.UmaVoltaAsync(Destino.ValidadorPcm);

    [Then("^o evento não deve estar mais no buffer$")]
    public async Task EntaoForaDoBuffer() => Assert.Equal(0, await Tamanho(Destino.ValidadorPcm));

    [Then("^deve existir um alerta crítico de envio desistido$")]
    public void EntaoAlertaDeDesistencia() =>
        Assert.Contains(Ambiente.Logs.Registros, r => r.Evento == "Envio.Desistencia" && r.Nivel == LogLevel.Critical);

    private async Task Montar(bool duravel = false, Action<OpcoesDoEnvio>? ajustar = null, Medidas? medidas = null)
    {
        _banco = duravel ? "aceitacao_" + Guid.NewGuid().ToString("N")[..12] : null;
        contexto.Ambiente = await AmbienteDeEnvio.CriarAsync(
            ajustar,
            conexaoDoMongo: duravel ? await MongoDaAceitacao.ConexaoAsync() : null,
            medidores: medidas?.Fabrica,
            bancoDoMongo: _banco);
    }

    private void Enfileirar(int quantidade)
    {
        for (var i = 0; i < quantidade; i++)
        {
            Assert.True(Ambiente.Envio.TentarEnfileirar(Exemplos.Chamada()));
        }
    }

    private async Task ResponderComRecusas(int status, int quantidade)
    {
        Ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = status, Rejected = [.. Enumerable.Range(0, quantidade).Select(i => new Recusa(i * 7, "campo inválido"))] }]);
        await Ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(3));
    }

    private void ConferirRecusados(int quantidade, string motivo)
    {
        Assert.Single(Ambiente.Pcm.Estado.Tentativas());
        Assert.Equal(quantidade, Ambiente.Logs.Registros.Count(r => r.Evento == "Envio.Descarte" && r.Mensagem.Contains(motivo, StringComparison.Ordinal)));
    }

    private Task<long> Tamanho(Destino destino) => Ambiente.Buffer.TamanhoAsync(destino, CancellationToken.None).AsTask();
}
