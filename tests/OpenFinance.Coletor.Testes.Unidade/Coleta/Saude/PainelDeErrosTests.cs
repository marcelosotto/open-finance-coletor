using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Coleta.Saude;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta.Saude;

/// <summary>O zoom dos erros: as chaves dos desfechos, o resumo em ordem de impacto e a evolução por hora (RN95).</summary>
public class PainelDeErrosTests
{
    private const string Delta = "dddddddd-0000-4000-8000-000000000000";
    private const string Gama = "99999999-0000-4000-8000-000000000000";
    private const string Transacoes = "/open-banking/accounts/v2/accounts/{accountId}/transactions";
    private const string Recursos = "/open-banking/resources/v3/resources";
    private static readonly DateTimeOffset Agora = new(2026, 12, 3, 22, 7, 30, TimeSpan.Zero);

    private static string Chave(string transmissora, string familia, string fluxo, string endpoint, string desfecho, string? codigo) =>
        ChavesDaSaude.DaColeta(transmissora, desfecho, familia, fluxo, endpoint, codigo).Last();

    private static ContagemDoPeriodo Periodo(DateTimeOffset inicio, params (string Chave, long Valor)[] valores) =>
        new(inicio, new ContagensSomadas(valores.ToDictionary(v => v.Chave, v => v.Valor)));

    [Fact]
    public void A_coleta_gera_a_chave_dos_desfechos_com_traco_no_que_falta()
    {
        var chaves = ChavesDaSaude.DaColeta(Delta, "falha_transitoria", "contas", "transacoes", Transacoes, "500").ToList();

        Assert.Equal(["coletas|" + Delta, "falhas|" + Delta, $"desfechos|{Delta}|contas|transacoes|{Transacoes}|falha_transitoria|500"], chaves);
        Assert.EndsWith("|sucesso|-", Chave(Delta, "contas", "transacoes", Transacoes, "sucesso", null), StringComparison.Ordinal);
        Assert.Equal(2, ChavesDaSaude.DaColeta(Delta, "falha_transitoria").Count());
    }

    [Fact]
    public void O_resumo_ordena_pelo_impacto_e_soma_como_a_saude()
    {
        var periodo = Periodo(
            Agora.AddMinutes(-30),
            (Chave(Delta, "contas", "transacoes", Transacoes, "sucesso", null), 60),
            (Chave(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500"), 140),
            (Chave(Delta, "recursos", "recursos", Recursos, "em_preparacao", "202"), 30),
            (Chave(Gama, "contas", "transacoes", Transacoes, "falha_transitoria", "500"), 120),
            (Chave(Gama, "contas", "transacoes", Transacoes, "sem_cota", "sem_cota"), 2),
            ("coletas|" + Delta, 999));
        var minutos = new[] { Periodo(Agora.AddMinutes(-3), (Chave(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500"), 4)) };
        var afetados = new[] { new FluxosComFalha(Delta, "contas", "transacoes", "falha_transitoria", "500", 150) };
        var nomes = new Dictionary<string, string> { [Delta] = "Banco Delta" };

        var resumo = PainelDeErros.Montar(Agora, Agora.AddHours(-1), Agora, 1, [periodo], minutos, afetados, nomes, null);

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
        Assert.False(resumo.Itens[2].ContaFalha);
        Assert.Equal("RN46b", resumo.Itens[2].Explicacao.Regra);
    }

    [Fact]
    public void O_resumo_filtra_pela_transmissora()
    {
        var periodo = Periodo(
            Agora,
            (Chave(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500"), 140),
            (Chave(Gama, "contas", "transacoes", Transacoes, "falha_transitoria", "500"), 120));

        var resumo = PainelDeErros.Montar(Agora, Agora.AddHours(-1), Agora, 1, [periodo], [], [], new Dictionary<string, string>(), Gama);

        var item = Assert.Single(resumo.Itens);
        Assert.Equal(Gama, item.Chave.Transmissora);
        Assert.Equal(120, resumo.Totais.Coletas);
    }

    [Fact]
    public void A_evolucao_marca_o_comeco_do_problema_e_se_ainda_acontece()
    {
        var de = PainelDeErros.Hora(Agora).AddHours(-5);
        string Erro() => Chave(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500");
        string Ok() => Chave(Delta, "contas", "transacoes", Transacoes, "sucesso", null);
        string Outro() => Chave(Delta, "contas", "transacoes", Transacoes, "timeout", "timeout");
        var horas = new[]
        {
            Periodo(de, (Ok(), 100), (Erro(), 3)),
            Periodo(de.AddHours(1), (Ok(), 100)),
            Periodo(de.AddHours(2), (Ok(), 100), (Outro(), 5)),
            Periodo(de.AddHours(3), (Ok(), 40), (Erro(), 60)),
            Periodo(de.AddHours(4), (Ok(), 30), (Erro(), 70)),
            Periodo(de.AddHours(5), (Ok(), 5), (Erro(), 20)),
        };
        var minutos = new[] { Periodo(Agora.AddMinutes(-1), (Erro(), 2)) };
        var filtro = new FiltroDosErros(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500");

        var evolucao = PainelDeErros.MontarEvolucao(Agora, de, 6, horas, minutos, filtro);

        Assert.Equal(6, evolucao.Itens.Count);
        Assert.Equal([3L, 0, 0, 60, 70, 20], evolucao.Itens.Select(h => h.Ocorrencias));
        Assert.Equal([103L, 100, 105, 100, 100, 25], evolucao.Itens.Select(h => h.Coletas));
        Assert.Equal(5, evolucao.Itens[2].ComFalha);
        Assert.Equal(de.AddHours(3), evolucao.InicioDoProblema);
        Assert.False(evolucao.ComecouAntesDaJanela);
        Assert.Equal(Agora.AddMinutes(-1), evolucao.UltimaEm);
        Assert.True(evolucao.AindaAcontecendo);
    }

    [Fact]
    public void A_evolucao_que_comeca_na_primeira_hora_diz_que_comecou_antes()
    {
        var de = PainelDeErros.Hora(Agora).AddHours(-1);
        var erro = Chave(Delta, "contas", "transacoes", Transacoes, "falha_transitoria", "500");

        var evolucao = PainelDeErros.MontarEvolucao(Agora, de, 2, [Periodo(de, (erro, 1)), Periodo(de.AddHours(1), (erro, 1))], [], new FiltroDosErros(Codigo: "500"));

        Assert.Equal(de, evolucao.InicioDoProblema);
        Assert.True(evolucao.ComecouAntesDaJanela);
        Assert.Null(evolucao.UltimaEm);
        Assert.False(evolucao.AindaAcontecendo);
    }

    [Fact]
    public void Sem_ocorrencia_nao_ha_comeco()
    {
        var de = PainelDeErros.Hora(Agora);

        var evolucao = PainelDeErros.MontarEvolucao(Agora, de, 1, [], [], new FiltroDosErros());

        Assert.Null(evolucao.InicioDoProblema);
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
