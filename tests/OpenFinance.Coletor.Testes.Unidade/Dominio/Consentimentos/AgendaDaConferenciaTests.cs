using OpenFinance.Coletor.Dominio.Consentimentos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Consentimentos;

/// <summary>O que a conferência roda e quando (T016, FR-005, FR-007).</summary>
public class AgendaDaConferenciaTests
{
    // 10:00 em Brasília (13:00 UTC): depois das 03:00 locais.
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset InteiraDeHoje = new(2026, 11, 25, 6, 30, 0, TimeSpan.Zero);
    private static readonly RegrasDaConferencia Regras = new();

    private static SituacaoDaConferencia Situacao(DateTimeOffset? ultima, DateTimeOffset? inteira = null) => new()
    {
        UltimaComSucesso = ultima,
        UltimaInteiraComSucesso = inteira ?? InteiraDeHoje,
    };

    [Fact]
    public void Base_vazia_le_a_lista_inteira()
    {
        var decisao = AgendaDaConferencia.Decidir(Agora, new SituacaoDaConferencia { BaseVazia = true, PedidoDeListaInteira = true }, Regras);

        Assert.Equal(new DecisaoDaConferencia(TipoDeConferencia.Inteira, AgendaDaConferencia.MotivoBaseVazia, null), decisao);
    }

    [Fact]
    public void O_pedido_da_troca_de_chave_le_a_lista_inteira()
    {
        var decisao = AgendaDaConferencia.Decidir(Agora, Situacao(Agora.AddMinutes(-1)) with { PedidoDeListaInteira = true }, Regras);

        Assert.Equal(TipoDeConferencia.Inteira, decisao.Tipo);
        Assert.Equal(AgendaDaConferencia.MotivoTrocaDaChave, decisao.Motivo);
    }

    [Fact]
    public void Depois_das_tres_sem_lista_inteira_hoje_le_a_lista_inteira()
    {
        var ontem = new DateTimeOffset(2026, 11, 24, 6, 30, 0, TimeSpan.Zero);

        var decisao = AgendaDaConferencia.Decidir(Agora, Situacao(Agora.AddMinutes(-5), ontem), Regras);

        Assert.Equal(TipoDeConferencia.Inteira, decisao.Tipo);
        Assert.Equal(AgendaDaConferencia.MotivoDiaria, decisao.Motivo);
    }

    [Fact]
    public void Sem_lista_inteira_nenhuma_depois_das_tres_le_a_lista_inteira()
    {
        var decisao = AgendaDaConferencia.Decidir(Agora, new SituacaoDaConferencia { UltimaComSucesso = Agora.AddMinutes(-5) }, Regras);

        Assert.Equal(AgendaDaConferencia.MotivoDiaria, decisao.Motivo);
    }

    [Fact]
    public void Antes_das_tres_a_lista_inteira_de_ontem_basta()
    {
        // 02:00 em Brasília.
        var madrugada = new DateTimeOffset(2026, 11, 25, 5, 0, 0, TimeSpan.Zero);
        var ontem = new DateTimeOffset(2026, 11, 24, 6, 30, 0, TimeSpan.Zero);

        var decisao = AgendaDaConferencia.Decidir(madrugada, Situacao(madrugada.AddMinutes(-5), ontem), Regras);

        Assert.Equal(TipoDeConferencia.Nenhuma, decisao.Tipo);
    }

    [Fact]
    public void Passada_uma_hora_busca_o_que_mudou_com_dez_minutos_de_folga()
    {
        var ultima = Agora.AddHours(-1);

        var decisao = AgendaDaConferencia.Decidir(Agora, Situacao(ultima), Regras);

        Assert.Equal(new DecisaoDaConferencia(TipoDeConferencia.Mudancas, AgendaDaConferencia.MotivoAgenda, ultima.AddMinutes(-10)), decisao);
    }

    [Fact]
    public void Antes_de_uma_hora_nao_roda_nada()
    {
        Assert.Same(DecisaoDaConferencia.Nada, AgendaDaConferencia.Decidir(Agora, Situacao(Agora.AddMinutes(-59)), Regras));
    }

    [Fact]
    public void Sem_rodada_com_sucesso_e_com_a_inteira_feita_le_a_lista_inteira()
    {
        var decisao = AgendaDaConferencia.Decidir(Agora, Situacao(null), Regras);

        Assert.Equal(new DecisaoDaConferencia(TipoDeConferencia.Inteira, AgendaDaConferencia.MotivoAgenda, null), decisao);
    }

    [Fact]
    public void Sem_filtro_a_rodada_de_hora_em_hora_le_a_lista_inteira()
    {
        var decisao = AgendaDaConferencia.Decidir(Agora, Situacao(Agora.AddHours(-2)), Regras with { SemFiltro = true });

        Assert.Equal(TipoDeConferencia.Inteira, decisao.Tipo);
        Assert.Equal(AgendaDaConferencia.MotivoAgenda, decisao.Motivo);
    }

    [Fact]
    public void Intervalo_folga_horario_e_fuso_sao_configuraveis()
    {
        var regras = new RegrasDaConferencia
        {
            Intervalo = TimeSpan.FromMinutes(15),
            Folga = TimeSpan.FromMinutes(2),
            HorarioDaInteira = new TimeOnly(23, 0),
            Fuso = TimeSpan.Zero,
        };
        var ultima = Agora.AddMinutes(-15);

        var decisao = AgendaDaConferencia.Decidir(Agora, Situacao(ultima, Agora.AddDays(-1)), regras);

        Assert.Equal(new DecisaoDaConferencia(TipoDeConferencia.Mudancas, AgendaDaConferencia.MotivoAgenda, ultima.AddMinutes(-2)), decisao);
        Assert.Equal(new DateTimeOffset(2026, 11, 25, 23, 0, 0, TimeSpan.Zero), AgendaDaConferencia.MarcoDaInteira(Agora, regras));
    }

    [Fact]
    public void O_marco_da_inteira_usa_o_dia_local()
    {
        // 01:00 UTC do dia 26 ainda é dia 25 em Brasília.
        var noite = new DateTimeOffset(2026, 11, 26, 1, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 11, 25, 3, 0, 0, TimeSpan.FromHours(-3)), AgendaDaConferencia.MarcoDaInteira(noite, Regras));
    }

    [Fact]
    public void A_agenda_exige_situacao_e_regras()
    {
        Assert.Throws<ArgumentNullException>(() => AgendaDaConferencia.Decidir(Agora, null!, Regras));
        Assert.Throws<ArgumentNullException>(() => AgendaDaConferencia.Decidir(Agora, new SituacaoDaConferencia(), null!));
        Assert.Throws<ArgumentNullException>(() => AgendaDaConferencia.MarcoDaInteira(Agora, null!));
    }
}
