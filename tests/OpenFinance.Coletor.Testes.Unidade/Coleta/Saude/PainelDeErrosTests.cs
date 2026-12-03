using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Coleta.Saude;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta.Saude;

/// <summary>O zoom dos erros: o resumo em ordem de impacto e a evolução por hora, a partir da tabela de execuções (RN95, ADR-012).</summary>
public class PainelDeErrosTests
{
    private const string Delta = "dddddddd-0000-4000-8000-000000000000";
    private const string Gama = "99999999-0000-4000-8000-000000000000";
    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";
    private const string Recursos = "/open-banking/resources/v3/resources";
    private static readonly DateTimeOffset Agora = new(2026, 12, 3, 22, 7, 30, TimeSpan.Zero);

    private static GrupoDeExecucoes Grupo(string transmissora, string familia, string fluxo, string? endpoint, string desfecho, string? codigo, long quantidade, DateTimeOffset? ultima = null) =>
        new(new ChaveDoDesfecho(transmissora, familia, fluxo, endpoint, desfecho, codigo), quantidade, ultima ?? Agora.AddMinutes(-30));

    [Fact]
    public void O_resumo_ordena_pelo_impacto_e_conta_como_a_saude()
    {
        var grupos = new[]
        {
            Grupo(Delta, "contas", "transacoes", Transacoes, "sucesso", null, 60),
            Grupo(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500", 140, Agora.AddMinutes(-3)),
            Grupo(Delta, "recursos", "recursos", Recursos, "em_preparacao", "202", 30),
            Grupo(Gama, "contas", "transacoes", Transacoes, "falha_transitoria", "500", 120),
            Grupo(Gama, "contas", "transacoes", Transacoes, "sem_cota", "sem_cota", 2),
        };
        var afetados = new[] { new FluxosComFalha(Delta, "contas", "transacoes", "falha_transitoria", "500", 150) };
        var nomes = new Dictionary<string, string> { [Delta] = "Banco Delta" };

        var resumo = PainelDeErros.Montar(Agora, Agora.AddHours(-1), Agora, 1, grupos, afetados, nomes);

        Assert.Equal(352, resumo.Totais.Coletas);
        Assert.Equal(260, resumo.Totais.ComFalha);
        Assert.Equal(292, resumo.Totais.SemSucesso);
        Assert.Equal(260d / 352, resumo.Totais.TaxaDeErro, 6);
        Assert.Equal([140L, 120, 30, 2], resumo.Itens.Select(i => i.Ocorrencias));
        var primeiro = resumo.Itens[0];
        Assert.Equal("Banco Delta", primeiro.Nome);
        Assert.Equal("500", primeiro.Chave.Codigo);
        Assert.Equal(Transacoes, primeiro.Chave.Endpoint);
        Assert.True(primeiro.ContaFalha);
        Assert.Equal(200, primeiro.ColetasDoEndpoint);
        Assert.Equal(150, primeiro.FluxosAfetados);
        Assert.Equal(Agora.AddMinutes(-3), primeiro.UltimaEm);
        Assert.True(primeiro.AindaAcontecendo);
        Assert.Equal("RN50", primeiro.Explicacao.Regra);
        Assert.Equal(Gama, resumo.Itens[1].Nome);
        Assert.False(resumo.Itens[1].AindaAcontecendo);
        Assert.Equal(0, resumo.Itens[1].FluxosAfetados);
        Assert.False(resumo.Itens[2].ContaFalha);
        Assert.Equal("RN46b", resumo.Itens[2].Explicacao.Regra);
    }

    [Fact]
    public void Sem_coleta_os_totais_e_a_taxa_sao_zero()
    {
        var resumo = PainelDeErros.Montar(Agora, Agora.AddHours(-1), Agora, 1, [], [], new Dictionary<string, string>());

        Assert.Empty(resumo.Itens);
        Assert.Equal(0, resumo.Totais.TaxaDeErro);
    }

    [Fact]
    public void A_janela_de_uma_hora_e_a_da_saude_e_a_maior_comeca_na_hora_cheia()
    {
        Assert.Equal((Agora.AddHours(-1), Agora), PainelDeErros.Janela(Agora, 1));
        Assert.Equal((new DateTimeOffset(2026, 12, 3, 20, 0, 0, TimeSpan.Zero), Agora), PainelDeErros.Janela(Agora, 3));
    }

    [Fact]
    public void A_evolucao_completa_as_horas_e_marca_o_comeco_do_problema()
    {
        var de = PainelDeErros.Hora(Agora).AddHours(-5);
        var serie = new SerieDosErros(
            [
                new HoraDosErros(de, 103, 3, 3),
                new HoraDosErros(de.AddHours(2), 105, 5, 0),
                new HoraDosErros(de.AddHours(3), 100, 60, 60),
                new HoraDosErros(de.AddHours(4), 100, 70, 70),
                new HoraDosErros(de.AddHours(5), 25, 20, 20),
            ],
            Agora.AddMinutes(-1));

        var evolucao = PainelDeErros.MontarEvolucao(Agora, de, 6, serie);

        Assert.Equal(6, evolucao.Itens.Count);
        Assert.Equal([3L, 0, 0, 60, 70, 20], evolucao.Itens.Select(h => h.Ocorrencias));
        Assert.Equal([103L, 0, 105, 100, 100, 25], evolucao.Itens.Select(h => h.Coletas));
        Assert.Equal(de.AddHours(3), evolucao.InicioDoProblema);
        Assert.False(evolucao.ComecouAntesDaJanela);
        Assert.Equal(Agora.AddMinutes(-1), evolucao.UltimaEm);
        Assert.True(evolucao.AindaAcontecendo);
    }

    [Fact]
    public void A_evolucao_que_comeca_na_primeira_hora_diz_que_comecou_antes()
    {
        var de = PainelDeErros.Hora(Agora).AddHours(-1);

        var evolucao = PainelDeErros.MontarEvolucao(Agora, de, 2, new SerieDosErros([new HoraDosErros(de, 1, 1, 1), new HoraDosErros(de.AddHours(1), 1, 1, 1)], Agora.AddMinutes(-40)));

        Assert.Equal(de, evolucao.InicioDoProblema);
        Assert.True(evolucao.ComecouAntesDaJanela);
        Assert.False(evolucao.AindaAcontecendo);
    }

    [Fact]
    public void Sem_ocorrencia_nao_ha_comeco()
    {
        var evolucao = PainelDeErros.MontarEvolucao(Agora, PainelDeErros.Hora(Agora), 1, new SerieDosErros([], null));

        Assert.Null(evolucao.InicioDoProblema);
        Assert.Null(evolucao.UltimaEm);
        Assert.False(evolucao.AindaAcontecendo);
        Assert.Equal(0, evolucao.Itens.Single().Coletas);
    }

    [Theory]
    [InlineData("ativo", "falha_transitoria", 2, 3)]
    [InlineData("ativo", "falha_transitoria", 7, 0)]
    [InlineData("ativo", "sucesso", 0, null)]
    [InlineData("ativo", "recurso_indisponivel_temporario", 1, null)]
    [InlineData("em_quarentena", "falha_transitoria", 5, null)]
    public void Faltam_para_a_quarentena_so_no_ativo_que_conta_falha(string estado, string desfecho, int falhas, int? faltam)
    {
        var fluxo = new FluxoConsultado("f", Delta, "c", "r", "contas", "transacoes", estado, null, null, desfecho, null, falhas, null, 0);

        Assert.Equal(faltam, fluxo.FaltamParaQuarentena);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(48, true)]
    [InlineData(49, false)]
    public void As_horas_vao_de_1_a_48(int horas, bool valida)
    {
        Assert.Equal(valida, PainelDeErros.ValidarHoras(horas) is null);
    }
}
