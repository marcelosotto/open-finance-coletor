using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Captura.Envio.Dominio;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Unidade.Envio;

/// <summary>T013: a seção Coletor:Envio, com os padrões e as validações (research R13).</summary>
public class OpcoesDoEnvioTests
{
    [Fact]
    public void Os_padroes_sao_os_do_uc09_e_da_rn63()
    {
        var opcoes = new OpcoesDoEnvio();
        Assert.Empty(opcoes.Validar());
        Assert.Equal(5_000, opcoes.Lote.MaxEventos);
        Assert.Equal(5 * 1024 * 1024, opcoes.Lote.MaxBytes);
        Assert.Equal(TimeSpan.FromSeconds(1), opcoes.Lote.MaxEspera);
        Assert.Equal(TimeSpan.FromSeconds(1), opcoes.Repeticao.Base);
        Assert.Equal(TimeSpan.FromSeconds(60), opcoes.Repeticao.Teto);
        Assert.Equal(TimeSpan.FromMinutes(15), opcoes.Repeticao.Prazo);
        Assert.Equal(TimeSpan.FromMinutes(5), opcoes.Repeticao.TesteDeCredencial);
        Assert.Equal(new LimitesDoLote(5_000, 5 * 1024 * 1024), opcoes.LimitesDoLote);
    }

    public static TheoryData<string, Action<OpcoesDoEnvio>> Invalidas => new()
    {
        { "Prazo", o => o.Repeticao.Prazo = o.Repeticao.Teto },
        { "Teto", o => o.Repeticao.Teto = o.Repeticao.Base },
        { "Base", o => o.Repeticao.Base = TimeSpan.Zero },
        { "MaxBytes", o => o.TetoDoCorpo = o.Lote.MaxBytes },
        { "MaxEventos", o => o.Lote.MaxEventos = 0 },
        { "MaxEspera", o => o.Lote.MaxEspera = TimeSpan.Zero },
        { "LimiteDaFila", o => o.LimiteDaFila = 0 },
        { "LimiteRigidoDoBufferDuravel", o => o.LimiteRigidoDoBufferDuravel = o.LimiteDoBufferDuravel - 1 },
        { "Ambiente", o => o.Ambiente = " " },
        { "Sistema", o => o.Produtor.Sistema = "" },
        { "ValidadorMqd:Url", o => o.Destinos.ValidadorMqd.Url = "ftp://x" },
        { "ValidadorPcm:Url", o => o.Destinos.ValidadorPcm.Url = "não é url" },
        { "Lease", o => o.Lease = TimeSpan.FromSeconds(1) },
        { "TesteDeCredencial", o => o.Repeticao.TesteDeCredencial = TimeSpan.Zero },
        { "TimeoutDaRequisicao", o => o.Repeticao.TimeoutDaRequisicao = TimeSpan.Zero },
    };

    [Theory]
    [MemberData(nameof(Invalidas))]
    public void Valor_invalido_falha_na_subida_nomeando_o_campo(string campo, Action<OpcoesDoEnvio> estragar)
    {
        var opcoes = new OpcoesDoEnvio();
        estragar(opcoes);
        var erro = Assert.Throws<OpcoesDoEnvioInvalidasException>(() =>
            new Microsoft.Extensions.DependencyInjection.ServiceCollection().AdicionarEnvioDeEventos(opcoes));
        Assert.Contains(erro.Falhas, f => f.Contains(campo, StringComparison.Ordinal));
    }

    [Fact]
    public void A_credencial_nunca_aparece_no_texto_das_opcoes()
    {
        var destino = new OpcoesDoDestino { Url = "http://srv.exemplo", Credencial = "segredo-de-teste" };
        Assert.DoesNotContain("segredo-de-teste", destino.ToString(), StringComparison.Ordinal);
        Assert.Contains("(definida)", destino.ToString(), StringComparison.Ordinal);
        Assert.Contains("(nenhuma)", new OpcoesDoDestino().ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_excecao_tem_os_construtores_comuns()
    {
        Assert.Empty(new OpcoesDoEnvioInvalidasException().Falhas);
        Assert.Single(new OpcoesDoEnvioInvalidasException("x").Falhas);
        Assert.Single(new OpcoesDoEnvioInvalidasException("x", new InvalidOperationException()).Falhas);
    }

    [Fact]
    public void O_produtor_tem_sistema_versao_e_instancia()
    {
        var identidade = EnvioDeEventos.CriarIdentidade(new OpcoesDoEnvio { Ambiente = "hml" });
        Assert.Equal("hml", identidade.Environment);
        var partes = identidade.Producer.Split('/');
        Assert.Equal(3, partes.Length);
        Assert.Equal("coletor", partes[0]);
        Assert.DoesNotContain("+", partes[1], StringComparison.Ordinal);
        Assert.NotEmpty(partes[2]);
    }

    [Fact]
    public void Os_textos_dos_motivos_e_destinos_sao_os_do_contrato()
    {
        Assert.Equal(
            ["fila_cheia", "buffer_cheio", "recusado_ingestor", "lote_invalido", "evento_grande_demais", "envio_falhou", "contexto_incompleto"],
            Enum.GetValues<MotivoDeDescarte>().Select(m => m.Texto()));
        Assert.Equal("ValidadorMqd", Destino.ValidadorMqd.Texto());
        Assert.Equal("ValidadorPcm", Destino.ValidadorPcm.Texto());
    }
}

/// <summary>T032: o POST com gzip e a credencial só quando existe (FR-009, FR-010, research R10).</summary>
public class ClienteHttpDeIngestorTests
{
    [Fact]
    public async Task Envia_o_array_comprimido_na_rota_do_event_type_sem_autorizacao()
    {
        var falso = new ManipuladorFalso(HttpStatusCode.Accepted);
        using var cliente = Cliente(falso, credencial: null);
        var lote = Lote(3);

        var resposta = await cliente.EnviarAsync(Destino.ValidadorMqd, "resposta.capturada", lote, TestContext.Current.CancellationToken);

        Assert.Equal(202, resposta.Status);
        Assert.Equal(new Uri("http://mqd.exemplo/ingestao/v1/resposta.capturada"), falso.Pedido!.RequestUri);
        Assert.Equal(HttpMethod.Post, falso.Pedido.Method);
        Assert.Contains("gzip", falso.Cabecalhos);
        Assert.Null(falso.Autorizacao);
        using var array = JsonDocument.Parse(falso.CorpoDescomprimido!);
        Assert.Equal(3, array.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Com_credencial_vai_o_bearer()
    {
        var falso = new ManipuladorFalso(HttpStatusCode.Accepted);
        using var cliente = Cliente(falso, credencial: "token-de-teste");
        await cliente.EnviarAsync(Destino.ValidadorPcm, "chamada.capturada", Lote(1), TestContext.Current.CancellationToken);
        Assert.Equal("Bearer token-de-teste", falso.Autorizacao);
    }

    [Fact]
    public async Task Le_o_retry_after_e_a_lista_de_recusados()
    {
        var falso = new ManipuladorFalso((HttpStatusCode)400, """{"rejected":[{"index":0,"reason":"x"}]}""", retryAfter: TimeSpan.FromSeconds(7));
        using var cliente = Cliente(falso, null);
        var resposta = await cliente.EnviarAsync(Destino.ValidadorMqd, "resposta.capturada", Lote(2), TestContext.Current.CancellationToken);
        Assert.Equal(400, resposta.Status);
        Assert.Equal(TimeSpan.FromSeconds(7), resposta.RetryAfter);
        Assert.Single(resposta.Corpo!.Rejected!);
    }

    [Fact]
    public async Task Falha_de_rede_e_timeout_viram_falha_de_rede()
    {
        using var semRede = Cliente(new ManipuladorFalso(erro: new HttpRequestException("sem rede")), null);
        Assert.Null((await semRede.EnviarAsync(Destino.ValidadorMqd, "resposta.capturada", Lote(1), TestContext.Current.CancellationToken)).Status);

        var opcoes = Opcoes(null);
        opcoes.Repeticao.TimeoutDaRequisicao = TimeSpan.FromMilliseconds(50);
        using var lento = new ClienteHttpDeIngestor(opcoes, TimeProvider.System, _ => new ManipuladorFalso(HttpStatusCode.Accepted, atraso: TimeSpan.FromSeconds(5)));
        Assert.Null((await lento.EnviarAsync(Destino.ValidadorMqd, "resposta.capturada", Lote(1), TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task Sem_url_nao_envia()
    {
        var opcoes = new OpcoesDoEnvio();
        var falso = new ManipuladorFalso(HttpStatusCode.Accepted);
        using var cliente = new ClienteHttpDeIngestor(opcoes, TimeProvider.System, _ => falso);
        var resposta = await cliente.EnviarAsync(Destino.ValidadorMqd, "resposta.capturada", Lote(1), TestContext.Current.CancellationToken);
        Assert.Null(resposta.Status);
        Assert.Null(falso.Pedido);
    }

    private static List<EventoNoBuffer> Lote(int quantidade) =>
        [.. Enumerable.Range(0, quantidade).Select(i => new EventoNoBuffer
        {
            EventId = Guid.NewGuid(),
            Destino = Destino.ValidadorMqd,
            EventType = "resposta.capturada",
            Json = Encoding.UTF8.GetBytes($$"""{"n":{{i}}}"""),
            ProducedAt = Itens.Zero,
            GravadoEm = Itens.Zero,
            PrazoAte = Itens.Zero.AddMinutes(15),
        })];

    private static OpcoesDoEnvio Opcoes(string? credencial) => new()
    {
        Destinos = new OpcoesDosDestinos
        {
            ValidadorMqd = new OpcoesDoDestino { Url = "http://mqd.exemplo", Credencial = credencial },
            ValidadorPcm = new OpcoesDoDestino { Url = "http://pcm.exemplo/", Credencial = credencial },
        },
    };

    private static ClienteHttpDeIngestor Cliente(ManipuladorFalso falso, string? credencial) =>
        new(Opcoes(credencial), TimeProvider.System, _ => falso);

    private sealed class ManipuladorFalso(
        HttpStatusCode status = HttpStatusCode.Accepted, string corpo = "", TimeSpan? retryAfter = null, Exception? erro = null, TimeSpan? atraso = null) : HttpMessageHandler
    {
        public HttpRequestMessage? Pedido { get; private set; }

        public string Cabecalhos { get; private set; } = string.Empty;

        public string? Autorizacao { get; private set; }

        public string? CorpoDescomprimido { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedido = request;
            Autorizacao = request.Headers.Authorization?.ToString();
            Cabecalhos = string.Join(",", request.Content!.Headers.ContentEncoding);
            await using (var gzip = new GZipStream(await request.Content.ReadAsStreamAsync(cancellationToken), CompressionMode.Decompress))
            using (var leitor = new StreamReader(gzip))
            {
                CorpoDescomprimido = await leitor.ReadToEndAsync(cancellationToken);
            }

            if (atraso is { } espera)
            {
                await Task.Delay(espera, cancellationToken);
            }

            if (erro is not null)
            {
                throw erro;
            }

            var resposta = new HttpResponseMessage(status) { Content = new StringContent(corpo) };
            if (retryAfter is { } ra)
            {
                resposta.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(ra);
            }

            return resposta;
        }
    }
}

/// <summary>T053 e T054: fila limitada que nunca espera (US4, RN05, G1).</summary>
public class BufferEmMemoriaTests
{
    [Fact]
    public async Task Com_a_fila_cheia_o_mais_novo_vai_para_o_descarte_e_o_outro_destino_segue()
    {
        var buffer = new BufferEmMemoria(new OpcoesDoEnvio { LimiteDaFila = 2 });
        var ct = TestContext.Current.CancellationToken;
        Assert.Null(await buffer.GravarAsync(Itens.Item(), ct));
        Assert.Null(await buffer.GravarAsync(Itens.Item(), ct));
        Assert.Equal(MotivoDeDescarte.FilaCheia, await buffer.GravarAsync(Itens.Item(), ct));
        Assert.Null(await buffer.GravarAsync(Itens.Item(destino: Destino.ValidadorPcm, eventType: "chamada.capturada"), ct));
        Assert.Equal(2, await buffer.TamanhoAsync(Destino.ValidadorMqd, ct));
        Assert.Equal(1, await buffer.TamanhoAsync(Destino.ValidadorPcm, ct));
    }

    /// <summary>
    /// G1 e SC-006: enfileirar nunca espera o envio. O enviador está rodando contra um ingestor que nunca
    /// responde; se alguma chamada esperasse por ele, o teste travaria e cairia no timeout. O p99 de 1 ms
    /// é medido pelo comando de carga (T065), porque um limite de tempo curto num runner compartilhado do
    /// CI dá falso alarme.
    /// </summary>
    [Fact(Timeout = 60_000)]
    public async Task Enfileirar_com_a_fila_cheia_nao_espera_nem_lanca()
    {
        var opcoes = new OpcoesDoEnvio
        {
            LimiteDaFila = 10,
            Destinos = new OpcoesDosDestinos { ValidadorMqd = new OpcoesDoDestino { Url = "http://mqd.exemplo" } },
        };
        var buffer = new BufferEmMemoria(opcoes);
        using var metricas = new MetricasDoEnvio();
        var travado = new ClienteTravado();
        using var enviador = new EnviadorDeEventos(
            buffer, travado, opcoes, TimeProvider.System, new SorteioDoEnvio(() => 0.5), metricas, new ControleDeVazao(opcoes), new RegistroDeLog());
        var envio = new EnvioDeEventos(buffer, opcoes, TimeProvider.System, metricas, NullLogger<EnvioDeEventos>.Instance);
        var evento = Exemplos.Resposta();
        await enviador.StartAsync(TestContext.Current.CancellationToken);
        for (var i = 0; i < 10; i++)
        {
            Assert.True(envio.TentarEnfileirar(evento));
        }

        await travado.Chamado.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var aceitos = 0;
        for (var i = 0; i < 100_000; i++)
        {
            aceitos += envio.TentarEnfileirar(evento) ? 1 : 0;
        }

        Assert.Equal(0, aceitos);
        Assert.Equal(10, await buffer.TamanhoAsync(Destino.ValidadorMqd, TestContext.Current.CancellationToken));
        await enviador.StopAsync(CancellationToken.None);
    }

    /// <summary>Um ingestor que recebe o lote e nunca responde.</summary>
    private sealed class ClienteTravado : IClienteDeIngestor
    {
        public TaskCompletionSource Chamado { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<RespostaHttp> EnviarAsync(Destino destino, string eventType, IReadOnlyList<EventoNoBuffer> lote, CancellationToken cancellationToken)
        {
            Chamado.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new RespostaHttp(202);
        }
    }

    [Fact]
    public async Task Evento_nulo_nao_lanca()
    {
        var opcoes = new OpcoesDoEnvio();
        using var metricas = new MetricasDoEnvio();
        var envio = new EnvioDeEventos(new BufferEmMemoria(opcoes), opcoes, TimeProvider.System, metricas, NullLogger<EnvioDeEventos>.Instance);
        Assert.False(envio.TentarEnfileirar(null!));
        Assert.True(await envio.GravarAsync(Exemplos.Chamada(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_reserva_respeita_a_ordem_e_a_devolucao()
    {
        var buffer = new BufferEmMemoria(new OpcoesDoEnvio());
        var ct = TestContext.Current.CancellationToken;
        var p1 = Itens.Item("c-1");
        var p2 = Itens.Item("c-1");
        await buffer.GravarAsync(p1, ct);
        await buffer.GravarAsync(p2, ct);
        var limites = new LimitesDoLote(10, 1_000_000);
        var agora = Itens.Zero.AddSeconds(2);

        Assert.Equal(new[] { p1 }, await buffer.ReservarLoteAsync(Destino.ValidadorMqd, limites, TimeSpan.FromSeconds(1), agora, ct));
        Assert.Empty(await buffer.ReservarLoteAsync(Destino.ValidadorMqd, limites, TimeSpan.FromSeconds(1), agora, ct));

        await buffer.DevolverAsync(Destino.ValidadorMqd, [p1], agora.AddSeconds(5), ct);
        Assert.Equal(1, p1.Tentativas);
        Assert.Empty(await buffer.ReservarLoteAsync(Destino.ValidadorMqd, limites, TimeSpan.FromSeconds(1), agora, ct));
        Assert.Equal(new[] { p1 }, await buffer.ReservarLoteAsync(Destino.ValidadorMqd, limites, TimeSpan.FromSeconds(1), agora.AddSeconds(5), ct));

        await buffer.ConfirmarAsync(Destino.ValidadorMqd, [p1], agora, ct);
        Assert.Equal(new[] { p2 }, await buffer.ReservarLoteAsync(Destino.ValidadorMqd, limites, TimeSpan.FromSeconds(1), agora.AddSeconds(5), ct));
        await buffer.DescartarAsync(Destino.ValidadorMqd, [p2], MotivoDeDescarte.RecusadoIngestor, "x", agora, ct);
        Assert.Equal(0, await buffer.TamanhoAsync(Destino.ValidadorMqd, ct));
    }

    [Fact]
    public async Task Vencidos_sao_os_nao_reservados_depois_do_prazo()
    {
        var buffer = new BufferEmMemoria(new OpcoesDoEnvio());
        var ct = TestContext.Current.CancellationToken;
        var item = Itens.Item();
        await buffer.GravarAsync(item, ct);
        Assert.Empty(await buffer.VencidosAsync(Destino.ValidadorMqd, item.PrazoAte.AddSeconds(-1), ct));
        Assert.Equal(new[] { item }, await buffer.VencidosAsync(Destino.ValidadorMqd, item.PrazoAte, ct));
        Assert.Empty(await buffer.ReservarLoteAsync(Destino.ValidadorMqd, new LimitesDoLote(10, 1_000_000), TimeSpan.Zero, item.PrazoAte, ct));
    }
}

/// <summary>T059: nenhum evento fica no buffer além do prazo (US5, cenário 2, SC-007, FR-017a).</summary>
public class PrazoDeEnvioTests
{
    [Fact]
    public async Task Depois_de_15_minutos_sem_aceite_o_evento_sai_como_envio_falhou()
    {
        var relogio = new FakeTimeProvider(Itens.Zero);
        var opcoes = new OpcoesDoEnvio
        {
            Destinos = new OpcoesDosDestinos { ValidadorPcm = new OpcoesDoDestino { Url = "http://pcm.exemplo" }, ValidadorMqd = new OpcoesDoDestino { Url = "http://mqd.exemplo" } },
        };
        var buffer = new BufferEmMemoria(opcoes);
        using var metricas = new MetricasDoEnvio();
        var log = new RegistroDeLog();
        var envio = new EnvioDeEventos(buffer, opcoes, relogio, metricas, NullLogger<EnvioDeEventos>.Instance);
        using var enviador = new EnviadorDeEventos(
            buffer, new ClienteForaDoAr(), opcoes, relogio, new SorteioDoEnvio(() => 0.5), metricas, new ControleDeVazao(opcoes), log);
        var ct = TestContext.Current.CancellationToken;

        Assert.True(envio.TentarEnfileirar(Exemplos.Chamada()));
        relogio.Advance(TimeSpan.FromSeconds(2));
        await enviador.ProcessarUmaVezAsync(Destino.ValidadorPcm, ct);
        Assert.Equal(1, await buffer.TamanhoAsync(Destino.ValidadorPcm, ct));

        relogio.Advance(TimeSpan.FromMinutes(15));
        await enviador.ProcessarUmaVezAsync(Destino.ValidadorPcm, ct);

        Assert.Equal(0, await buffer.TamanhoAsync(Destino.ValidadorPcm, ct));
        Assert.Contains(log.Registros, r => r.Evento == "Envio.Desistencia" && r.Nivel == Microsoft.Extensions.Logging.LogLevel.Critical);
    }

    private sealed class ClienteForaDoAr : IClienteDeIngestor
    {
        public Task<RespostaHttp> EnviarAsync(Destino destino, string eventType, IReadOnlyList<EventoNoBuffer> lote, CancellationToken cancellationToken) =>
            Task.FromResult(new RespostaHttp(503));
    }
}

/// <summary>Logger que guarda o nome do evento e o nível.</summary>
internal sealed class RegistroDeLog : Microsoft.Extensions.Logging.ILogger<EnviadorDeEventos>
{
    public List<(string Evento, Microsoft.Extensions.Logging.LogLevel Nivel, string Mensagem)> Registros { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

    public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (Registros)
        {
            Registros.Add((eventId.Name ?? string.Empty, logLevel, formatter(state, exception)));
        }
    }
}
