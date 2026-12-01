using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta.Saude;

/// <summary>Fontes da saúde em memória, para o painel e a foto (T011, T016).</summary>
internal sealed class FontesFalsas : IInstancias, ILeituraDaSaude, IContagensDaSaude, IFotosDeSaude, IAlertas
{
    public List<Instancia> Instancias { get; } = [];

    public List<FluxosDaTransmissora> Fluxos { get; } = [];

    public EstadoDoBuffer Buffer { get; set; } = new(0, null);

    public Dictionary<string, string> Nomes { get; } = new(StringComparer.Ordinal);

    /// <summary>As contagens de cada minuto.</summary>
    public Dictionary<DateTimeOffset, Dictionary<string, long>> Contagens { get; } = [];

    public HashSet<DateTimeOffset> Travados { get; } = [];

    public List<FotoDeSaude> Fotos { get; } = [];

    public List<IReadOnlyList<AlertaDesejado>> Aplicados { get; } = [];

    public MudancasDeAlertas Mudancas { get; set; } = new([], []);

    public void Contar(DateTimeOffset minuto, string chave, long valor)
    {
        if (!Contagens.TryGetValue(minuto, out var doMinuto))
        {
            Contagens[minuto] = doMinuto = new Dictionary<string, long>(StringComparer.Ordinal);
        }

        doMinuto[chave] = doMinuto.GetValueOrDefault(chave) + valor;
    }

    public Task GravarSinalAsync(SinalDeVida sinal, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MarcarParadaAsync(string instancia, DateTimeOffset em, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<Instancia>> ListarAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Instancia>>(Instancias);

    public Task<IReadOnlyList<FluxosDaTransmissora>> FluxosPorTransmissoraAsync(DateTimeOffset agora, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FluxosDaTransmissora>>(Fluxos);

    public Task<EstadoDoBuffer> BufferAsync(CancellationToken cancellationToken) => Task.FromResult(Buffer);

    public Task<IReadOnlyDictionary<string, string>> NomesDasTransmissorasAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(Nomes);

    public Task<ContagensSomadas> SomarAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var soma = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (chave, valor) in Contagens.Where(c => c.Key >= de && c.Key < ate).SelectMany(c => c.Value))
        {
            soma[chave] = soma.GetValueOrDefault(chave) + valor;
        }

        return Task.FromResult(new ContagensSomadas(soma));
    }

    public int Tentativas { get; private set; }

    public bool FalharNaProxima { get; set; }

    public Task<bool> PegarMinutoAsync(DateTimeOffset minuto, string dono, CancellationToken cancellationToken)
    {
        Tentativas++;
        if (FalharNaProxima)
        {
            FalharNaProxima = false;
            throw new InvalidOperationException("MongoDB fora");
        }

        return Task.FromResult(Travados.Add(minuto));
    }

    public Task GravarAsync(FotoDeSaude foto, CancellationToken cancellationToken)
    {
        Fotos.Add(foto);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FotoDeSaude>> LerAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FotoDeSaude>>(Fotos.Where(f => f.Em >= de && f.Em < ate).ToList());

    public Task<MudancasDeAlertas> AplicarAsync(IReadOnlyList<AlertaDesejado> desejados, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        Aplicados.Add(desejados);
        return Task.FromResult(Mudancas);
    }

    public Task<IReadOnlyList<Alerta>> ListarAsync(string? estado, string? nivel, int teto, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Alerta>>([]);
}

/// <summary>O cálculo da saúde com as fontes em memória (FR-006 a FR-010, FR-013, T011).</summary>
public class PainelDeSaudeTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 9, 0, 30, TimeSpan.Zero);
    private static readonly DateTimeOffset Minuto = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private readonly FontesFalsas _fontes = new();

    private PainelDeSaude Painel() => new(_fontes, _fontes, _fontes, _fontes, new OpcoesDaSaude(), new FakeTimeProvider(Agora));

    private void Instancia(string id, int segundosSemSinal, params string[] papeis) =>
        _fontes.Instancias.Add(new Instancia(id, "host", papeis, Agora.AddHours(-1), Agora.AddSeconds(-segundosSemSinal)));

    [Fact]
    public async Task Sem_instancia_de_coleta_ativa_o_semaforo_fica_vermelho_e_conta_as_paradas()
    {
        Instancia("gateway-1", 10, Papeis.Gateway);
        Instancia("coleta-1", 300, Papeis.Coleta);

        var saude = await Painel().CalcularAsync(CancellationToken.None);

        Assert.Equal(Cor.Vermelho, saude.Semaforo);
        Assert.Equal("Nenhuma instância de coleta ativa", saude.Motivo);
        Assert.Equal((1, 1), (saude.InstanciasAtivas, saude.InstanciasParadas));
        Assert.Equal(Agora, saude.AtualizadoEm);
    }

    [Fact]
    public async Task A_tabela_junta_os_fluxos_as_contagens_da_ultima_hora_e_os_nomes()
    {
        Instancia("coleta-1", 10, Papeis.Coleta);
        _fontes.Nomes["lento"] = "Banco Lento";
        _fontes.Fluxos.Add(new FluxosDaTransmissora("lento", 3, Agora.AddHours(-2), 2, 1, 40));
        _fontes.Contar(Minuto, "coletas|lento", 8);
        _fontes.Contar(Minuto.AddMinutes(-59), "coletas|lento", 2);
        _fontes.Contar(Minuto.AddMinutes(-59), "falhas|lento", 1);
        _fontes.Contar(Minuto.AddMinutes(-60), "coletas|lento", 100);
        _fontes.Contar(Minuto, "r429|lento", 4);
        _fontes.Contar(Minuto, "r423|lento", 5);
        _fontes.Contar(Minuto, "r529|lento", 6);
        _fontes.Contar(Minuto, "coletas|so-contagem", 1);

        var saude = await Painel().CalcularAsync(CancellationToken.None);

        Assert.Equal(Cor.Vermelho, saude.Semaforo);
        Assert.Equal("Banco Lento com 2 h de atraso", saude.Motivo);
        Assert.Equal(new LinhaDaSaude("lento", "Banco Lento", Cor.Vermelho, 3, 120, 10, 4, 5, 6, 0.1, 2, 1), saude.Transmissoras[0]);
        Assert.Equal(new LinhaDaSaude("so-contagem", "so-contagem", Cor.Verde, 0, 0, 1, 0, 0, 0, 0, 0, 0), saude.Transmissoras[1]);
    }

    [Fact]
    public async Task Envio_captura_buffer_e_base_saem_das_contagens_da_ultima_hora()
    {
        Instancia("coleta-1", 10, Papeis.Coleta);
        _fontes.Buffer = new EstadoDoBuffer(12, Agora.AddSeconds(-90));
        _fontes.Contar(Minuto, "aceites|ValidadorPcm", 50);
        _fontes.Contar(Minuto, "descartes|ValidadorPcm|recusado_ingestor", 2);
        _fontes.Contar(Minuto, "descartes|ValidadorMqd|lote_invalido", 1);
        _fontes.Contar(Minuto, "descartes|ValidadorPcm|fila_cheia", 3);
        _fontes.Contar(Minuto, "gateway|200", 40);
        _fontes.Contar(Minuto, "gateway_descarte|fila_cheia", 3);
        _fontes.Contar(Minuto, "base|gravada", 7);
        _fontes.Contar(Minuto, "base|falha", 1);

        var saude = await Painel().CalcularAsync(CancellationToken.None);

        Assert.Equal(Cor.Vermelho, saude.Semaforo);
        Assert.Equal("6 descartes na última hora", saude.Motivo);
        Assert.Equal(50, saude.Envio.AceitesPorDestino["ValidadorPcm"]);
        Assert.Equal(2, saude.Envio.RecusasPorDestino["ValidadorPcm"]);
        Assert.Equal(1, saude.Envio.RecusasPorDestino["ValidadorMqd"]);
        Assert.Equal(3, saude.Envio.DescartesPorMotivo["fila_cheia"]);
        Assert.Equal((12, 90), (saude.Envio.BufferTamanho, saude.Envio.BufferIdadeMaisAntigoSegundos));
        Assert.Equal(40, saude.Captura.ChamadasPorResultado["200"]);
        Assert.Equal(3, saude.Captura.DescartesPorMotivo["fila_cheia"]);
        Assert.Equal(new BaseDaSaude(7, 1), saude.BaseDeTransacoes);
    }

    [Fact]
    public async Task Tudo_em_dia_fica_verde()
    {
        Instancia("coleta-1", 10, Papeis.Coleta, Papeis.Gateway);
        _fontes.Fluxos.Add(new FluxosDaTransmissora("estavel", 0, null, 0, 0, 10));

        var saude = await Painel().CalcularAsync(CancellationToken.None);

        Assert.Equal((Cor.Verde, Semaforo.TudoEmDia), (saude.Semaforo, saude.Motivo));
        Assert.Equal(0, saude.Envio.BufferIdadeMaisAntigoSegundos);
    }

    [Fact]
    public async Task A_foto_tem_a_fila_as_coletas_do_minuto_e_o_buffer()
    {
        _fontes.Fluxos.Add(new FluxosDaTransmissora("lento", 3, Agora.AddHours(-2), 0, 0, 40));
        _fontes.Buffer = new EstadoDoBuffer(5, Agora.AddSeconds(-30));
        var anterior = Minuto.AddMinutes(-1);
        _fontes.Contar(anterior, "coletas|lento", 2);
        _fontes.Contar(anterior, "coletas|novo", 1);
        _fontes.Contar(anterior, "descartes|ValidadorPcm|fila_cheia", 4);
        _fontes.Contar(Minuto, "coletas|lento", 99);

        var foto = await Painel().MontarFotoAsync(anterior, CancellationToken.None);

        Assert.Equal(anterior, foto.Em);
        Assert.Equal([new FotoDaTransmissora("lento", 3, Agora.AddHours(-2), 2), new FotoDaTransmissora("novo", 0, null, 1)], foto.Transmissoras);
        Assert.Equal((5L, 30L, 4L), (foto.BufferTamanho, foto.BufferIdadeSegundos, foto.BufferDescartes));
    }

    [Fact]
    public async Task Os_alertas_olham_a_janela_de_cinco_minutos()
    {
        Instancia("coleta-1", 10, Papeis.Coleta);
        _fontes.Buffer = new EstadoDoBuffer(1, Agora.AddMinutes(-3));
        var anterior = Minuto.AddMinutes(-1);
        _fontes.Contar(anterior.AddMinutes(-4), "descartes|ValidadorPcm|envio_falhou", 1);
        _fontes.Contar(anterior, "descartes|ValidadorMqd|recusado_ingestor", 2);
        _fontes.Contar(anterior, "parametros_invalidos", 1);
        _fontes.Contar(anterior.AddMinutes(-5), "descartes|ValidadorPcm|fila_cheia", 9);

        var alertas = await Painel().AvaliarAlertasAsync(anterior, CancellationToken.None);

        Assert.Equal(
            [TiposDeAlerta.Descarte, TiposDeAlerta.EnvioDesistido, TiposDeAlerta.AtrasoDeEnvio, TiposDeAlerta.IngestorRecusando, TiposDeAlerta.ParametroInvalido],
            alertas.Select(a => a.Tipo));
        Assert.Equal("3 descartes nos últimos 5 min", alertas[0].Detalhe);
    }

    [Fact]
    public async Task A_serie_soma_as_transmissoras_ou_filtra_uma()
    {
        _fontes.Fotos.Add(new FotoDeSaude(Minuto.AddMinutes(-2), [new FotoDaTransmissora("a", 3, null, 1), new FotoDaTransmissora("b", 4, null, 2)], 7, 8, 0));
        _fontes.Fotos.Add(new FotoDeSaude(Minuto.AddMinutes(-1), [new FotoDaTransmissora("a", 1, null, 5)], 0, 0, 0));
        _fontes.Fotos.Add(new FotoDeSaude(Minuto, [], 0, 0, 0));

        var todas = await Painel().SerieAsync(Minuto.AddMinutes(-2), Minuto, null, CancellationToken.None);
        var b = await Painel().SerieAsync(Minuto.AddMinutes(-2), Minuto, "b", CancellationToken.None);

        Assert.Equal([new PontoDaSerie(Minuto.AddMinutes(-2), 7, 3, 7, 8), new PontoDaSerie(Minuto.AddMinutes(-1), 1, 5, 0, 0)], todas);
        Assert.Equal([new PontoDaSerie(Minuto.AddMinutes(-2), 4, 2, 7, 8), new PontoDaSerie(Minuto.AddMinutes(-1), 0, 0, 0, 0)], b);
        await Assert.ThrowsAsync<ArgumentException>(() => Painel().SerieAsync(Minuto, Minuto.AddHours(-1), null, CancellationToken.None));
    }

    [Fact]
    public void A_configuracao_da_saude_e_validada()
    {
        Assert.Empty(new OpcoesDaSaude().Validar());
        var invalida = new OpcoesDaSaude
        {
            Semaforo = new OpcoesDoSemaforo { AtrasoAmarelo = TimeSpan.FromHours(2) },
            Alertas = new OpcoesDosAlertas { Janela = TimeSpan.Zero },
            Despejo = TimeSpan.Zero,
        };
        Assert.Equal(3, invalida.Validar().Count);
    }
}

/// <summary>A foto do minuto: trava, foto, alertas e a espera até a próxima virada (FR-011, FR-014, T016).</summary>
public class FotoDoMinutoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 9, 1, 10, TimeSpan.Zero);
    private static readonly DateTimeOffset Minuto = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private readonly FontesFalsas _fontes = new();
    private readonly FakeTimeProvider _relogio = new(Agora);

    private FotoDoMinuto Foto(MetricasDaColeta metricas, FakeTimeProvider? relogio = null) => new(
        new PainelDeSaude(_fontes, _fontes, _fontes, _fontes, new OpcoesDaSaude(), relogio ?? _relogio),
        _fontes,
        _fontes,
        new IdentidadeDaInstancia("a"),
        metricas,
        relogio ?? _relogio,
        NullLogger<FotoDoMinuto>.Instance);

    [Fact]
    public async Task So_quem_ganha_a_trava_grava_a_foto_e_confere_os_alertas()
    {
        using var metricas = new MetricasDaColeta();
        var alerta = new Alerta("1", TiposDeAlerta.Descarte, NiveisDeAlerta.Vermelho, EstadosDoAlerta.Aberto, null, "1 descartes", Agora, null);
        _fontes.Mudancas = new MudancasDeAlertas([alerta], [alerta with { Estado = EstadosDoAlerta.Resolvido, Transmissora = "lento" }]);

        Assert.True(await Foto(metricas).RodarAsync(Minuto, CancellationToken.None));
        Assert.False(await Foto(metricas).RodarAsync(Minuto, CancellationToken.None));

        Assert.Single(_fontes.Fotos);
        Assert.Single(_fontes.Aplicados);
        Assert.Contains(_fontes.Aplicados[0], a => a.Tipo == TiposDeAlerta.NenhumaInstanciaAtiva);
    }

    [Theory]
    [InlineData(0, 70)]
    [InlineData(10, 60)]
    [InlineData(59, 11)]
    public void Acorda_dez_segundos_depois_da_proxima_virada(int segundo, int espera)
    {
        Assert.Equal(TimeSpan.FromSeconds(espera), FotoDoMinuto.AteAProxima(Minuto.AddSeconds(segundo)));
    }

    [Fact]
    public async Task O_servico_grava_a_foto_do_minuto_que_terminou_e_segue_depois_de_uma_falha()
    {
        using var metricas = new MetricasDaColeta();
        var relogio = new FakeTimeProvider(Minuto.AddSeconds(50));
        _fontes.FalharNaProxima = true;
        using var foto = Foto(metricas, relogio);

        await foto.StartAsync(CancellationToken.None);
        await AvancarAte(relogio, () => _fontes.Tentativas >= 1);
        await AvancarAte(relogio, () => _fontes.Fotos.Count == 1);
        await foto.StopAsync(CancellationToken.None);

        // O minuto que falhou (9h00) fica sem foto, e a foto gravada é de um minuto que já terminou. Com a máquina ocupada,
        // o serviço pode ler a hora depois de o relógio falso andar mais um minuto, por isso o teste não fixa qual.
        var em = _fontes.Fotos[0].Em;
        Assert.True(em >= Minuto.AddMinutes(1), $"foto de {em:HH:mm}");
        Assert.True(em.AddMinutes(1) <= relogio.GetUtcNow(), $"foto de {em:HH:mm} antes de o minuto terminar");
        Assert.Equal(0, em.Second);
    }

    /// <summary>Avança o relógio falso aos poucos até a condição valer, dando tempo ao serviço de reagendar.</summary>
    private static async Task AvancarAte(FakeTimeProvider relogio, Func<bool> condicao)
    {
        for (var i = 0; i < 100 && !condicao(); i++)
        {
            relogio.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(20);
        }

        Assert.True(condicao());
    }
}
