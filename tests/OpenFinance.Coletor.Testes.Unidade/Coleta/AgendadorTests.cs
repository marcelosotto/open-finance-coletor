using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta;

/// <summary>O laço de uma transmissora e o supervisor, com o relógio falso e um repositório em memória (T047, T053).</summary>
public sealed class AgendadorTests : IDisposable
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _relogio = new(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero));
    private readonly RepositorioEmMemoria _repositorio = new();
    private readonly MetricasDaColeta _metricas = new();
    private readonly RegrasDoAgendamento _regras = new() { Teto = 50, Concorrencia = 2 };

    public void Dispose() => _metricas.Dispose();

    private LacoDaTransmissora Laco(IExecucaoDeFluxo execucao, RegrasDoAgendamento? regras = null) =>
        new("banco-estavel", _repositorio, execucao, regras ?? _regras, new IdentidadeDaInstancia("a"), _metricas, _relogio, NullLogger.Instance);

    [Fact]
    public async Task Um_fluxo_longo_nao_segura_os_outros_e_o_claim_pede_so_as_vagas_livres()
    {
        // Teto de 2 e 2 vagas: com o claim por lote, o fluxo longo seguraria o seguinte até terminar.
        _repositorio.Vencidos("banco-estavel", 6);
        using var soltar = new CancellationTokenSource();
        var execucao = new ExecucaoContada { Segurar = id => id.EndsWith(":0", StringComparison.Ordinal), Soltar = soltar.Token };
        using var parar = new CancellationTokenSource();
        var laco = Laco(execucao, new RegrasDoAgendamento { Teto = 2, Concorrencia = 2 }).RodarAsync(parar.Token);

        await Esperar(() => _repositorio.Gravados.Count == 5);
        Assert.DoesNotContain("banco-estavel:contas:r:0", _repositorio.Gravados.Keys);
        Assert.True(_repositorio.MaiorTetoPedido <= 2, $"o claim pediu {_repositorio.MaiorTetoPedido}");
        Assert.True(execucao.MaximoAoMesmoTempo <= 2);

        await soltar.CancelAsync();
        await Esperar(() => _repositorio.Gravados.Count == 6);
        await parar.CancelAsync();
        await laco.WaitAsync(Prazo, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Com_as_vagas_cheias_o_laco_nao_pede_claim_ate_uma_abrir()
    {
        _repositorio.Vencidos("banco-estavel", 4);
        using var soltar = new CancellationTokenSource();
        var execucao = new ExecucaoContada { Segurar = _ => true, Soltar = soltar.Token };
        using var parar = new CancellationTokenSource();
        var laco = Laco(execucao).RodarAsync(parar.Token);

        await Esperar(() => execucao.Chamadas == 2);
        var claims = _repositorio.Claims;
        _relogio.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(claims, _repositorio.Claims);

        await soltar.CancelAsync();
        await Esperar(() => _repositorio.Gravados.Count == 4);
        await parar.CancelAsync();
        await laco.WaitAsync(Prazo, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Sem_fluxo_vencido_espera_o_intervalo_curto_sem_chamar_nada()
    {
        var execucao = new ExecucaoContada();
        using var parar = new CancellationTokenSource();
        var laco = Laco(execucao).RodarAsync(parar.Token);

        await Esperar(() => _repositorio.Claims == 1);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        _relogio.Advance(TimeSpan.FromSeconds(4));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(1, _repositorio.Claims);

        _relogio.Advance(TimeSpan.FromSeconds(1));
        await Esperar(() => _repositorio.Claims == 2);
        Assert.Equal(0, execucao.Chamadas);

        await parar.CancelAsync();
        await laco;
    }

    [Fact]
    public async Task Com_fluxos_executa_ate_a_concorrencia_e_grava_cada_resultado()
    {
        _repositorio.Vencidos("banco-estavel", 5);
        var execucao = new ExecucaoContada();

        Assert.Equal(5, await Laco(execucao).CicloAsync(TestContext.Current.CancellationToken));

        Assert.Equal(5, execucao.Chamadas);
        Assert.True(execucao.MaximoAoMesmoTempo <= 2);
        Assert.Equal(5, _repositorio.Gravados.Count);
    }

    [Fact]
    public async Task Uma_gravacao_recusada_e_contada_e_uma_falha_nao_derruba_os_outros()
    {
        _repositorio.Vencidos("banco-estavel", 3);
        _repositorio.Recusar = id => id.EndsWith(":0", StringComparison.Ordinal);
        var execucao = new ExecucaoContada { Falhar = id => id.EndsWith(":1", StringComparison.Ordinal) };

        Assert.Equal(3, await Laco(execucao).CicloAsync(TestContext.Current.CancellationToken));

        Assert.Equal([$"banco-estavel:contas:r:2"], _repositorio.Gravados.Keys);
    }

    [Fact]
    public async Task Um_lease_perdido_na_renovacao_cancela_a_execucao_sem_gravar()
    {
        _repositorio.Vencidos("banco-estavel", 1);
        _repositorio.Perder = true;
        var execucao = new ExecucaoContada { EsperarCancelamento = true };

        var ciclo = Laco(execucao).CicloAsync(TestContext.Current.CancellationToken);
        await Esperar(() => execucao.Chamadas == 1);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        _relogio.Advance(_regras.Renovacao);

        Assert.Equal(1, await ciclo.WaitAsync(Prazo, TestContext.Current.CancellationToken));
        Assert.Empty(_repositorio.Gravados);
        Assert.Equal(1, execucao.Canceladas);
    }

    [Fact]
    public async Task A_renovacao_mantem_o_lease_de_quem_ainda_trabalha()
    {
        _repositorio.Vencidos("banco-estavel", 1);
        var execucao = new ExecucaoContada { EsperarCancelamento = true };
        using var parar = new CancellationTokenSource();

        var ciclo = Laco(execucao).CicloAsync(parar.Token);
        await Esperar(() => execucao.Chamadas == 1);
        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            _relogio.Advance(_regras.Renovacao);
            await Esperar(() => _repositorio.Renovacoes > i);
        }

        Assert.Equal(0, execucao.Canceladas);
        await parar.CancelAsync();
        await ciclo.WaitAsync(Prazo, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Sem_execucao_registrada_o_supervisor_nao_sobe()
    {
        using var supervisor = new Supervisor(_repositorio, null, _regras, new IdentidadeDaInstancia("a"), _metricas, _relogio, NullLoggerFactory.Instance);

        Assert.Equal(-1, await supervisor.SupervisionarAsync(TestContext.Current.CancellationToken));
        await supervisor.StartAsync(TestContext.Current.CancellationToken);
        await supervisor.ExecuteTask!.WaitAsync(Prazo, TestContext.Current.CancellationToken);
        Assert.Empty(supervisor.Transmissoras);
    }

    [Fact]
    public async Task O_supervisor_abre_um_laco_por_transmissora_nova_e_nunca_dois()
    {
        using var parar = new CancellationTokenSource();
        using var supervisor = new Supervisor(_repositorio, new ExecucaoContada(), _regras, new IdentidadeDaInstancia("a"), _metricas, _relogio, NullLoggerFactory.Instance);
        _repositorio.Transmissoras.AddRange(["banco-estavel", "banco-lento"]);

        Assert.Equal(2, await supervisor.SupervisionarAsync(parar.Token));
        Assert.Equal(0, await supervisor.SupervisionarAsync(parar.Token));
        _repositorio.Transmissoras.Add("banco-novo");
        Assert.Equal(1, await supervisor.SupervisionarAsync(parar.Token));
        Assert.Equal(3, supervisor.Transmissoras.Count);

        await parar.CancelAsync();
    }

    private static async Task Esperar(Func<bool> condicao)
    {
        var limite = DateTime.UtcNow + Prazo;
        while (!condicao())
        {
            Assert.True(DateTime.UtcNow < limite, "a condição não aconteceu no prazo.");
            await Task.Delay(10);
        }
    }

    private sealed class ExecucaoContada : IExecucaoDeFluxo
    {
        private int _emCurso;
        private int _chamadas;
        private int _canceladas;

        public Func<string, bool> Falhar { get; init; } = _ => false;

        public bool EsperarCancelamento { get; init; }

        /// <summary>Os fluxos que só terminam quando <see cref="Soltar"/> for cancelado.</summary>
        public Func<string, bool> Segurar { get; init; } = _ => false;

        public CancellationToken Soltar { get; init; }

        public int Chamadas => Volatile.Read(ref _chamadas);

        public int Canceladas => Volatile.Read(ref _canceladas);

        public int MaximoAoMesmoTempo { get; private set; }

        public async Task<ResultadoDaExecucao> ExecutarAsync(FluxoPego fluxo, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _chamadas);
            var agora = Interlocked.Increment(ref _emCurso);
            MaximoAoMesmoTempo = Math.Max(MaximoAoMesmoTempo, agora);
            try
            {
                await Task.Delay(5, CancellationToken.None);
                if (Falhar(fluxo.Id))
                {
                    throw new InvalidOperationException("falha provocada");
                }

                if (Segurar(fluxo.Id))
                {
                    try
                    {
                        await Task.Delay(Timeout.Infinite, Soltar);
                    }
                    catch (OperationCanceledException)
                    {
                        // Solto: termina com sucesso.
                    }
                }

                if (EsperarCancelamento)
                {
                    try
                    {
                        await Task.Delay(Timeout.Infinite, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        Interlocked.Increment(ref _canceladas);
                        throw;
                    }
                }

                return new ResultadoDaExecucao("sucesso");
            }
            finally
            {
                Interlocked.Decrement(ref _emCurso);
            }
        }
    }

    /// <summary>Só o que o agendador usa; o resto não é chamado.</summary>
    private sealed class RepositorioEmMemoria : IRepositorioDeFluxos
    {
        private readonly ConcurrentQueue<FluxoPego> _vencidos = new();
        private int _claims;
        private int _renovacoes;
        private readonly Lock _trava = new();
        private int _maiorTeto;

        public List<string> Transmissoras { get; } = [];

        public ConcurrentDictionary<string, ResultadoDaExecucao> Gravados { get; } = new(StringComparer.Ordinal);

        public Func<string, bool> Recusar { get; set; } = _ => false;

        public bool Perder { get; set; }

        public int Claims => Volatile.Read(ref _claims);

        public int Renovacoes => Volatile.Read(ref _renovacoes);

        public int MaiorTetoPedido => Volatile.Read(ref _maiorTeto);

        public void Vencidos(string transmissora, int quantidade)
        {
            for (var i = 0; i < quantidade; i++)
            {
                _vencidos.Enqueue(new FluxoPego($"{transmissora}:contas:r:{i}", transmissora, "c", "contas", $"r{i}", "transacoes", "P1D", "a", 1));
            }
        }

        public Task<IReadOnlyList<FluxoPego>> PegarAsync(string transmissora, int teto, string dono, DateTimeOffset agora, DateTimeOffset ate, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _claims);
            lock (_trava)
            {
                _maiorTeto = Math.Max(_maiorTeto, teto);
            }

            var pegos = new List<FluxoPego>();
            while (pegos.Count < teto && _vencidos.TryDequeue(out var fluxo))
            {
                pegos.Add(fluxo);
            }

            return Task.FromResult<IReadOnlyList<FluxoPego>>(pegos);
        }

        public Task<IReadOnlyCollection<string>> RenovarAsync(IReadOnlyCollection<FluxoPego> fluxos, DateTimeOffset ate, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _renovacoes);
            return Task.FromResult<IReadOnlyCollection<string>>(Perder ? [.. fluxos.Select(f => f.Id)] : []);
        }

        public Task<bool> GravarResultadoAsync(FluxoPego fluxo, ResultadoDaExecucao resultado, DateTimeOffset agora, CancellationToken cancellationToken)
        {
            if (Recusar(fluxo.Id))
            {
                return Task.FromResult(false);
            }

            Gravados[fluxo.Id] = resultado;
            return Task.FromResult(true);
        }

        public Task<IReadOnlyDictionary<string, long>> VencidosPorTransmissoraAsync(DateTimeOffset agora, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> TransmissorasComFluxoAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([.. Transmissoras]);

        public Task GarantirAsync(IReadOnlyCollection<FluxoDesejado> fluxos, DateTimeOffset agora, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> AtualizarConsentimentoAsync(Consentimento consentimento, DateTimeOffset agora, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> BloquearVencidosAsync(DateTimeOffset ate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> MarcarRecursosAusentesAsync(string consentId, IReadOnlyCollection<string> presentes, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> DesligarAsync(string familia, string fluxo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> LigarAsync(string familia, string fluxo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> AtualizarPeriodicidadeAsync(string familia, string fluxo, string periodicidade, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlySet<string>> LigadosAplicadosAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task GravarLigadosAplicadosAsync(IReadOnlyCollection<string> ligados, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
