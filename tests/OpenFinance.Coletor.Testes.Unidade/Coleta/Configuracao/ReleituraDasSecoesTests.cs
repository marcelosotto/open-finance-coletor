using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta.Configuracao;

/// <summary>A releitura das seções e o estado vivo (T007).</summary>
public class ReleituraDasSecoesTests
{
    private readonly RepositorioEmMemoria _repositorio = new();
    private readonly TransmissorasEmMemoria _transmissoras = new();
    private readonly FakeTimeProvider _relogio = new(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));

    private ReleituraDasSecoes Releitura(ConfiguracaoViva viva, ValoresIniciais? iniciais = null) =>
        new(_repositorio, _transmissoras, viva, iniciais ?? ValoresIniciais.Padrao, ["canal-a"], TimeSpan.FromSeconds(30), _relogio, NullLogger<ReleituraDasSecoes>.Instance);

    [Fact]
    public async Task Sem_secao_semeia_a_versao_1_com_o_valor_do_servico()
    {
        var iniciais = ValoresIniciais.Padrao with { Cota = new ValorDaCota(15, 60) };
        var viva = new ConfiguracaoViva(ValoresIniciais.Padrao);

        await Releitura(viva, iniciais).AtualizarAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new ValorDaCota(15, 60), viva.Cota);
        Assert.Equal(1, viva.Versao(Secoes.Cota));
        Assert.Equal(5, _repositorio.Secoes.Count);
        Assert.Equal(0, viva.Versao("nada"));
    }

    [Fact]
    public async Task A_versao_nova_troca_o_valor_e_avisa()
    {
        var viva = new ConfiguracaoViva(ValoresIniciais.Padrao);
        var avisos = 0;
        viva.Mudou += (_, _) => avisos++;
        var releitura = Releitura(viva);
        await releitura.AtualizarAsync(TestContext.Current.CancellationToken);
        await releitura.AtualizarAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, avisos);

        _repositorio.Mudar(Secoes.Coleta, JsonDasSecoes.Escrever(new ValorDaColeta(60, 10, 0.5, 10)));
        _transmissoras.Desligadas.Add("org-lenta");
        await releitura.AtualizarAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new ValorDaColeta(60, 10, 0.5, 10), viva.Coleta);
        Assert.True(viva.Desligada("ORG-LENTA"));
        Assert.Equal(1, avisos);
    }

    [Fact]
    public async Task Valor_invalido_no_banco_mantem_o_ultimo_valido()
    {
        var viva = new ConfiguracaoViva(ValoresIniciais.Padrao);
        var releitura = Releitura(viva);
        await releitura.AtualizarAsync(TestContext.Current.CancellationToken);

        _repositorio.Mudar(Secoes.Semaforo, JsonDasSecoes.Escrever(new ValorDoSemaforo(10, 20, 5)));
        _repositorio.Mudar(Secoes.Cota, "{\"tetoDaColetaPct\":\"vinte\"}");
        _repositorio.Mudar(Secoes.DestinosDeAlerta, JsonDasSecoes.Escrever(new ValorDosDestinos(["canal-x"], [], [])));
        await releitura.AtualizarAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ValorDoSemaforo.Padrao, viva.Semaforo);
        Assert.Equal(ValorDaCota.Padrao, viva.Cota);
        Assert.Equal(ValorDosDestinos.Padrao, viva.DestinosDeAlerta);
    }

    [Fact]
    public async Task Banco_fora_do_ar_mantem_tudo()
    {
        var viva = new ConfiguracaoViva(ValoresIniciais.Padrao with { Cota = new ValorDaCota(10, 50) });
        _repositorio.Fora = true;
        _transmissoras.Fora = true;

        await Releitura(viva).AtualizarAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new ValorDaCota(10, 50), viva.Cota);
        Assert.Empty(viva.Desligadas);
    }

    [Fact]
    public async Task Sem_cadastro_de_transmissoras_nenhuma_fica_desligada()
    {
        var viva = new ConfiguracaoViva(ValoresIniciais.Padrao);

        await new ReleituraDasSecoes(_repositorio, null, viva, ValoresIniciais.Padrao, [], TimeSpan.FromSeconds(30), _relogio, NullLogger<ReleituraDasSecoes>.Instance)
            .AtualizarAsync(TestContext.Current.CancellationToken);

        Assert.False(viva.Desligada("qualquer"));
    }

    [Fact]
    public async Task O_servico_rele_a_cada_intervalo()
    {
        var viva = new ConfiguracaoViva(ValoresIniciais.Padrao);
        using var releitura = Releitura(viva);
        await releitura.StartAsync(TestContext.Current.CancellationToken);
        _repositorio.Mudar(Secoes.Cota, JsonDasSecoes.Escrever(new ValorDaCota(15, 70)));

        for (var i = 0; i < 50 && viva.Cota.TetoDaColetaPct != 15; i++)
        {
            _relogio.Advance(TimeSpan.FromSeconds(30));
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        await releitura.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal(15, viva.Cota.TetoDaColetaPct);
    }

    [Fact]
    public void Os_valores_iniciais_tem_json_por_secao()
    {
        foreach (var secao in Secoes.Todas.Where(s => s != Secoes.Fluxos))
        {
            Assert.StartsWith("{", ValoresIniciais.Padrao.Json(secao), StringComparison.Ordinal);
        }

        Assert.Throws<SecaoDesconhecidaException>(() => ValoresIniciais.Padrao.Json(Secoes.Fluxos));
    }

    [Fact]
    public void O_json_das_secoes_e_estrito()
    {
        Assert.Equal(new ValorDaCota(20, 70), JsonDasSecoes.Ler<ValorDaCota>("{\"tetoDaColetaPct\":20,\"paradaPeloTotalPct\":70}"));
        Assert.Throws<ValorInvalidoException>(() => JsonDasSecoes.Ler<ValorDaCota>("{\"tetoDaColetaPct\":20}"));
        Assert.Throws<ValorInvalidoException>(() => JsonDasSecoes.Ler<ValorDaCota>("{\"tetoDaColetaPct\":20,\"paradaPeloTotalPct\":70,\"outro\":1}"));
        Assert.Throws<ValorInvalidoException>(() => JsonDasSecoes.Ler<ValorDaCota>("null"));
        Assert.Throws<ValorInvalidoException>(() => JsonDasSecoes.Ler<ValorDaCota>("não é json"));
    }

    [Fact]
    public void As_excecoes_tem_mensagem()
    {
        Assert.NotEmpty(new SecaoDesconhecidaException().Message);
        Assert.Equal("x", new SecaoDesconhecidaException("x").Message);
        Assert.NotNull(new SecaoDesconhecidaException("x", new InvalidOperationException()).InnerException);
        Assert.Single(new ValorInvalidoException().Erros);
        Assert.Equal("x", new ValorInvalidoException("x").Erros[0].Mensagem);
        Assert.Single(new ValorInvalidoException("x", new InvalidOperationException()).Erros);
        Assert.NotEmpty(new TransmissoraRepetidaException().Message);
        Assert.Equal("x", new TransmissoraRepetidaException("x").Message);
        Assert.NotNull(new TransmissoraRepetidaException("x", new InvalidOperationException()).InnerException);
        Assert.NotEmpty(new TransmissoraDesatualizadaException().Message);
        Assert.Equal("x", new TransmissoraDesatualizadaException("x").Message);
        Assert.NotNull(new TransmissoraDesatualizadaException("x", new InvalidOperationException()).InnerException);
    }

    private sealed class RepositorioEmMemoria : IRepositorioDeSecoes
    {
        public Dictionary<string, SecaoGravada> Secoes { get; } = new(StringComparer.Ordinal);

        public bool Fora { get; set; }

        public void Mudar(string secao, string json) =>
            Secoes[secao] = new SecaoGravada(secao, (Secoes.TryGetValue(secao, out var atual) ? atual.Versao : 0) + 1, json, DateTimeOffset.UnixEpoch);

        public Task<SecaoGravada?> LerAsync(string secao, CancellationToken cancellationToken) =>
            Fora ? throw new TimeoutException("fora") : Task.FromResult(Secoes.GetValueOrDefault(secao));

        public Task<bool> SemearAsync(string secao, string valorJson, DateTimeOffset agora, CancellationToken cancellationToken)
        {
            if (Secoes.ContainsKey(secao))
            {
                return Task.FromResult(false);
            }

            Secoes[secao] = new SecaoGravada(secao, 1, valorJson, agora);
            return Task.FromResult(true);
        }

        public Task<bool> GravarAsync(string secao, long versaoLida, string valorJson, Autoria autoria, DateTimeOffset agora, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class TransmissorasEmMemoria : ITransmissoras
    {
        public HashSet<string> Desligadas { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool Fora { get; set; }

        public Task<IReadOnlySet<string>> DesligadasAsync(CancellationToken cancellationToken) =>
            Fora ? throw new TimeoutException("fora") : Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(Desligadas, StringComparer.OrdinalIgnoreCase));

        public Task<Pagina<Transmissora>> ListarAsync(int limite, string? depoisDe, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Transmissora?> ObterAsync(string organisationId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Transmissora> CadastrarAsync(string organisationId, string nome, bool ativa, Autoria autoria, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Transmissora?> MudarAsync(string organisationId, long versaoLida, string? nome, bool? ativa, Autoria autoria, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
