using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A conferência da base com a lista falsa (T020, FR-005 a FR-007, RN18a).</summary>
public sealed class ConferenciaTests(ContainersFixture containers) : IAsyncLifetime
{
    private ListaFalsa _lista = null!;
    private AmbienteDaColeta _ambiente = null!;
    private HttpClient _cliente = null!;
    private LogsEmMemoria _logs = null!;

    public async ValueTask InitializeAsync()
    {
        _lista = await ListaFalsa.IniciarAsync();
        _logs = new LogsEmMemoria();
        _ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo, _lista.Endereco, _logs);
        _cliente = new HttpClient();
        await Indices.CriarAsync(_ambiente.Banco, CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        _cliente.Dispose();
        _ambiente.Dispose();
        await _lista.DisposeAsync();
    }

    [Fact]
    public async Task Com_a_base_vazia_le_a_lista_inteira_e_grava_tudo()
    {
        _lista.Por(Fixtures.Mariana());
        _lista.Por(Fixtures.Joao());
        _lista.Por(Fixtures.Carla());

        var decisao = await RodarAsync();

        Assert.Equal(new DecisaoDaConferencia(TipoDeConferencia.Inteira, AgendaDaConferencia.MotivoBaseVazia, null), decisao);
        Assert.Equal(3, await ContarAsync(ColecoesDaColeta.Consentimentos));
        var rodada = await UltimaRodadaAsync();
        Assert.Equal("ok", rodada["resultado"].AsString);
        Assert.Equal(2, rodada["paginas"].AsInt32);
        Assert.Equal(3, rodada["gravados"].AsInt32);
        Assert.DoesNotContain(Fixtures.DocumentoDeMariana, _logs.Tudo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Depois_de_uma_hora_busca_so_o_que_mudou_com_dez_minutos_de_folga()
    {
        _lista.Por(Fixtures.Mariana());
        _lista.Por(Fixtures.Joao());
        await RodarAsync();
        var inicio = _ambiente.Relogio.GetUtcNow();
        _ambiente.Relogio.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(TipoDeConferencia.Nenhuma, (await RodarAsync())!.Tipo);

        _lista.Por(Fixtures.Joao(EstadosDoConsentimento.Rejeitado, atualizadoEm: inicio.AddMinutes(5)));
        _ambiente.Relogio.Advance(TimeSpan.FromMinutes(30));
        var decisao = await RodarAsync();

        Assert.Equal(new DecisaoDaConferencia(TipoDeConferencia.Mudancas, AgendaDaConferencia.MotivoAgenda, inicio.AddMinutes(-10)), decisao);
        var rodada = await UltimaRodadaAsync();
        Assert.Equal(1, rodada["lidos"].AsInt32);
        Assert.Equal(1, rodada["gravados"].AsInt32);
        Assert.Contains("atualizadoDesde=", _lista.Pedidos.Last(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uma_revogacao_sem_evento_bloqueia_os_fluxos_em_ate_uma_hora_e_dez_minutos()
    {
        _lista.Por(Fixtures.Mariana());
        await RodarAsync();
        await GarantirFluxoDeMarianaAsync();
        var revogadaEm = _ambiente.Relogio.GetUtcNow().AddMinutes(1);
        _lista.Por(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado, revogadaEm));

        _ambiente.Relogio.Advance(TimeSpan.FromHours(1));
        await RodarAsync();

        var fluxo = await _ambiente.FluxoAsync(IdDoFluxoDeMariana);
        Assert.Equal(EstadosDoFluxo.Bloqueado, fluxo["estado"].AsString);
        Assert.Equal(MotivosDoFluxo.ConsentimentoRevogado, fluxo["motivo"].AsString);
        Assert.True(_ambiente.Relogio.GetUtcNow() - revogadaEm <= TimeSpan.FromMinutes(70));
    }

    [Fact]
    public async Task Um_ativo_ausente_da_lista_inteira_nao_e_bloqueado_e_e_alertado()
    {
        _lista.Por(Fixtures.Mariana());
        _lista.Por(Fixtures.Joao());
        await RodarAsync();
        await GarantirFluxoDeMarianaAsync();
        _lista.Tirar("urn:bancoestavel:MARIANA01");

        _ambiente.Relogio.Advance(TimeSpan.FromDays(1));
        var decisao = await RodarAsync();

        Assert.Equal(AgendaDaConferencia.MotivoDiaria, decisao!.Motivo);
        Assert.Equal(EstadosDoFluxo.Ativo, (await _ambiente.FluxoAsync(IdDoFluxoDeMariana))["estado"].AsString);
        Assert.Equal(1, (await UltimaRodadaAsync())["ausentes"].AsInt32);
        Assert.Contains(_logs.Linhas, l => l.Contains("Conferencia.Ausente", StringComparison.Ordinal) && l.Contains("urn:bancoestavel:MARIANA01", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Uma_lista_que_falha_no_meio_nao_conta_e_a_seguinte_repete_o_intervalo()
    {
        _lista.Por(Fixtures.Mariana());
        await RodarAsync();
        var inicio = _ambiente.Relogio.GetUtcNow();
        for (var i = 0; i < 4; i++)
        {
            _lista.Por(Fixtures.Objeto($"urn:bancoestavel:C{i}", Fixtures.BancoEstavel, "https://api.bancoestavel.exemplo", Fixtures.DocumentoDeJoao, "AUTHORISED", inicio, null, false));
        }

        _lista.FalharNaPagina = 2;
        _ambiente.Relogio.Advance(TimeSpan.FromHours(1));
        var falhou = await RodarAsync();
        var rodadaQueFalhou = await UltimaRodadaAsync();
        Assert.Equal("falha", rodadaQueFalhou["resultado"].AsString);
        Assert.Contains("página 2", rodadaQueFalhou["falha"].AsString, StringComparison.Ordinal);

        _ambiente.Relogio.Advance(TimeSpan.FromMinutes(1));
        var seguinte = await RodarAsync();

        Assert.Equal(falhou!.AtualizadoDesde, seguinte!.AtualizadoDesde);
        Assert.Equal(inicio.AddMinutes(-10), seguinte.AtualizadoDesde);
        var rodadaCerta = await UltimaRodadaAsync();
        Assert.Equal("ok", rodadaCerta["resultado"].AsString);
        Assert.True(rodadaCerta["falha"].IsBsonNull);
        Assert.Contains(_logs.Linhas, l => l.Contains("Conferencia.Falhou", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Fluxos_de_consentimento_vencido_sao_bloqueados_no_fim_da_rodada()
    {
        _lista.Por(Fixtures.Mariana());
        await RodarAsync();
        await _ambiente.Fluxos.GarantirAsync([FluxoDeMariana with { ExpiraEm = _ambiente.Relogio.GetUtcNow().AddMinutes(30) }], _ambiente.Relogio.GetUtcNow(), CancellationToken.None);

        _ambiente.Relogio.Advance(TimeSpan.FromHours(1));
        await RodarAsync();

        var fluxo = await _ambiente.FluxoAsync(IdDoFluxoDeMariana);
        Assert.Equal(EstadosDoFluxo.Bloqueado, fluxo["estado"].AsString);
        Assert.Equal(MotivosDoFluxo.ConsentimentoVencido, fluxo["motivo"].AsString);
    }

    [Fact]
    public async Task Sem_filtro_a_rodada_de_hora_em_hora_le_a_lista_inteira()
    {
        _lista.Por(Fixtures.Mariana());
        await RodarAsync();
        _ambiente.Opcoes.Conferencia.SemFiltro = true;
        _ambiente.Relogio.Advance(TimeSpan.FromHours(1));

        var decisao = await RodarAsync();

        Assert.Equal(TipoDeConferencia.Inteira, decisao!.Tipo);
        Assert.DoesNotContain("atualizadoDesde", _lista.Pedidos.Last(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_pedido_da_troca_de_chave_le_a_lista_inteira_e_e_atendido()
    {
        _lista.Por(Fixtures.Mariana());
        await RodarAsync();
        await _ambiente.Travas.PedirListaInteiraAsync(_ambiente.Relogio.GetUtcNow(), "local-2", CancellationToken.None);
        _ambiente.Relogio.Advance(TimeSpan.FromMinutes(1));

        var decisao = await RodarAsync();

        Assert.Equal(AgendaDaConferencia.MotivoTrocaDaChave, decisao!.Motivo);
        Assert.False(await _ambiente.Travas.HaPedidoDeListaInteiraAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Duas_instancias_ao_mesmo_tempo_rodam_uma_conferencia_so()
    {
        _lista.Por(Fixtures.Mariana());

        await Task.WhenAll(RodarAsync("instancia-a"), RodarAsync("instancia-b"), RodarAsync("instancia-c"));

        Assert.Equal(1, await ContarAsync(ColecoesDaColeta.Conferencias));
        Assert.Single(_lista.Pedidos);
    }

    private const string IdDoFluxoDeMariana = $"{Fixtures.BancoEstavel}:contas:conta-mariana-1:transacoes";

    private static FluxoDesejado FluxoDeMariana => new()
    {
        Transmissora = Fixtures.BancoEstavel,
        ConsentId = "urn:bancoestavel:MARIANA01",
        Familia = "contas",
        ResourceId = "conta-mariana-1",
        Fluxo = "transacoes",
        Estado = EstadosDoFluxo.Ativo,
        ConsentimentoAutorizado = true,
        RecursoDisponivel = true,
        StatusDoRecurso = "AVAILABLE",
        Periodicidade = "P1D",
    };

    private Task GarantirFluxoDeMarianaAsync() =>
        _ambiente.Fluxos.GarantirAsync([FluxoDeMariana], _ambiente.Relogio.GetUtcNow(), CancellationToken.None);

    private async Task<DecisaoDaConferencia?> RodarAsync(string instancia = "instancia-a") =>
        await _ambiente.Conferencia(_cliente, instancia).RodarSeDevidaAsync(TestContext.Current.CancellationToken);

    private Task<long> ContarAsync(string colecao) =>
        _ambiente.Colecao(colecao).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty);

    private Task<BsonDocument> UltimaRodadaAsync() =>
        _ambiente.Colecao(ColecoesDaColeta.Conferencias).Find(FilterDefinition<BsonDocument>.Empty).Sort(Builders<BsonDocument>.Sort.Descending("_id")).FirstAsync();
}
