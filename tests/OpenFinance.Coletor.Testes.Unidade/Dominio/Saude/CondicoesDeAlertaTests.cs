using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Saude;

/// <summary>As condições da tabela de alertas do guia de operação e a janela da série (FR-013, FR-014, T003).</summary>
public class CondicoesDeAlertaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<AlertaDesejado> Avaliar(
        int ativas = 1, long descartes = 0, long desistencias = 0, long recusas = 0, long parametros = 0, TimeSpan? idade = null, params LinhaDaTransmissora[] linhas) =>
        CondicoesDeAlerta.Avaliar(new EntradaDosAlertas(ativas, descartes, desistencias, recusas, parametros, idade, linhas), LimitesDosAlertas.Padrao, Agora);

    [Fact]
    public void Tudo_em_dia_nao_abre_nada()
    {
        Assert.Empty(Avaliar(idade: TimeSpan.FromSeconds(60), linhas: new LinhaDaTransmissora("a", "Banco Estável", 3, Agora.AddMinutes(-60), TotalDeFluxos: 100, Quarentenas: 1)));
    }

    [Fact]
    public void Cada_condicao_abre_o_tipo_com_o_nivel_da_tabela()
    {
        var alertas = Avaliar(0, 2, 1, 4, 1, TimeSpan.FromSeconds(90));

        Assert.Equal(
            [
                (TiposDeAlerta.NenhumaInstanciaAtiva, NiveisDeAlerta.Vermelho),
                (TiposDeAlerta.Descarte, NiveisDeAlerta.Vermelho),
                (TiposDeAlerta.EnvioDesistido, NiveisDeAlerta.Vermelho),
                (TiposDeAlerta.AtrasoDeEnvio, NiveisDeAlerta.Amarelo),
                (TiposDeAlerta.IngestorRecusando, NiveisDeAlerta.Amarelo),
                (TiposDeAlerta.ParametroInvalido, NiveisDeAlerta.Informativo),
            ],
            alertas.Select(a => (a.Tipo, a.Nivel)));
        Assert.All(alertas, a => Assert.Null(a.Transmissora));
        Assert.Equal("2 descartes nos últimos 5 min", alertas[1].Detalhe);
        Assert.Equal("Evento mais antigo do buffer com 90 s", alertas[3].Detalhe);
    }

    [Fact]
    public void Atraso_da_coleta_e_quarentena_em_massa_sao_por_transmissora()
    {
        var lento = new LinhaDaTransmissora("lento", "Banco Lento", 1, Agora.AddMinutes(-61));
        var instavel = new LinhaDaTransmissora("instavel", "Banco Instável", TotalDeFluxos: 200, Quarentenas: 3);
        var vazio = new LinhaDaTransmissora("vazio", "Banco Vazio", Quarentenas: 3);

        var alertas = Avaliar(linhas: [lento, instavel, vazio]);

        Assert.Equal(2, alertas.Count);
        Assert.Equal(new AlertaDesejado(TiposDeAlerta.AtrasoDaColeta, "lento", NiveisDeAlerta.Amarelo, "Banco Lento com 1 h 1 min de atraso"), alertas[0]);
        Assert.Equal(new AlertaDesejado(TiposDeAlerta.QuarentenaEmMassa, "instavel", NiveisDeAlerta.Informativo, "Banco Instável com 3 de 200 fluxos em quarentena na última hora"), alertas[1]);
    }

    [Fact]
    public void Os_limites_dos_alertas_sao_validados()
    {
        Assert.Empty(LimitesDosAlertas.Padrao.Validar("A"));
        var falhas = new LimitesDosAlertas(TimeSpan.Zero, TimeSpan.Zero, 1, TimeSpan.FromSeconds(30)).Validar("A");
        Assert.Equal(4, falhas.Count);
        Assert.Single(new LimitesDosAlertas(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(1), 0, TimeSpan.FromMinutes(1)).Validar("A"));
    }

    [Fact]
    public void A_janela_da_serie_tem_no_maximo_24_horas_e_o_fim_depois_do_inicio()
    {
        Assert.Null(JanelaDaSerie.Validar(Agora.AddHours(-24), Agora));
        Assert.NotNull(JanelaDaSerie.Validar(Agora.AddHours(-25), Agora));
        Assert.NotNull(JanelaDaSerie.Validar(Agora, Agora));
        Assert.NotNull(JanelaDaSerie.Validar(Agora, Agora.AddMinutes(-1)));
    }

    [Fact]
    public void O_minuto_e_truncado_em_utc()
    {
        var hora = new DateTimeOffset(2026, 11, 25, 6, 1, 59, 900, TimeSpan.FromHours(-3));

        Assert.Equal(new DateTimeOffset(2026, 11, 25, 9, 1, 0, TimeSpan.Zero), JanelaDaSerie.Minuto(hora));
    }
}
