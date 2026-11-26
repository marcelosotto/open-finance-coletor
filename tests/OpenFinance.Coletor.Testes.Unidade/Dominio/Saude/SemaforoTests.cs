using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Saude;

/// <summary>O semáforo, o motivo, a taxa de erro e a instância ativa (RN80, RN82, T003).</summary>
public class SemaforoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly LimitesDoSemaforo Limites = LimitesDoSemaforo.Padrao;

    private static LinhaDaTransmissora Banco(string nome, TimeSpan? atraso = null, long coletas = 0, long falhas = 0) =>
        new(nome.Replace(' ', '-'), nome, Vencidos: atraso is null ? 0 : 1, MaisAntigoEm: atraso is null ? null : Agora - atraso, Coletas: coletas, Falhas: falhas);

    private static ResultadoDoSemaforo Calcular(int ativas = 1, long descartes = 0, params LinhaDaTransmissora[] linhas) =>
        Semaforo.Calcular(new EntradaDoSemaforo(ativas, descartes, linhas), Limites, Agora);

    [Fact]
    public void Sem_instancia_de_coleta_ativa_fica_vermelho()
    {
        var resultado = Calcular(ativas: 0);

        Assert.Equal(Cor.Vermelho, resultado.Cor);
        Assert.Equal("Nenhuma instância de coleta ativa", resultado.Motivo);
    }

    [Fact]
    public void Duas_horas_de_atraso_fica_vermelho()
    {
        var resultado = Calcular(linhas: Banco("Banco Lento", TimeSpan.FromHours(2)));

        Assert.Equal(Cor.Vermelho, resultado.Cor);
        Assert.Equal("Banco Lento com 2 h de atraso", resultado.Motivo);
        Assert.Equal(Cor.Vermelho, resultado.CorPorTransmissora["Banco-Lento"]);
    }

    [Theory]
    [InlineData(1, "1 descarte na última hora")]
    [InlineData(3, "3 descartes na última hora")]
    public void Descarte_na_ultima_hora_fica_vermelho(long descartes, string motivo)
    {
        var resultado = Calcular(descartes: descartes);

        Assert.Equal(Cor.Vermelho, resultado.Cor);
        Assert.Equal(motivo, resultado.Motivo);
    }

    [Fact]
    public void Vinte_minutos_de_atraso_fica_amarelo()
    {
        var resultado = Calcular(linhas: Banco("Banco Instável", TimeSpan.FromMinutes(20)));

        Assert.Equal(Cor.Amarelo, resultado.Cor);
        Assert.Equal("Banco Instável com 20 min de atraso", resultado.Motivo);
    }

    [Fact]
    public void Taxa_de_erro_de_sete_por_cento_fica_amarelo()
    {
        var resultado = Calcular(linhas: Banco("Banco Instável", coletas: 100, falhas: 7));

        Assert.Equal(Cor.Amarelo, resultado.Cor);
        Assert.Equal("Banco Instável com 7% de erro na última hora", resultado.Motivo);
    }

    [Fact]
    public void Tudo_em_dia_fica_verde()
    {
        var resultado = Calcular(linhas: [Banco("Banco Estável", TimeSpan.FromMinutes(5), 100, 5), Banco("Banco Instável")]);

        Assert.Equal(Cor.Verde, resultado.Cor);
        Assert.Equal(Semaforo.TudoEmDia, resultado.Motivo);
        Assert.All(resultado.CorPorTransmissora.Values, c => Assert.Equal(Cor.Verde, c));
    }

    [Fact]
    public void O_motivo_nomeia_o_pior_atraso_e_os_outros_da_mesma_cor()
    {
        var resultado = Calcular(linhas: [Banco("Banco Instável", TimeSpan.FromMinutes(70)), Banco("Banco Lento", TimeSpan.FromHours(2)), Banco("Banco Estável", TimeSpan.FromMinutes(20))]);

        Assert.Equal("Banco Lento com 2 h de atraso (e mais 1 transmissora)", resultado.Motivo);
        Assert.Equal(Cor.Amarelo, resultado.CorPorTransmissora["Banco-Estável"]);
    }

    [Fact]
    public void Mais_de_uma_transmissora_no_plural()
    {
        var resultado = Calcular(linhas: [Banco("A", TimeSpan.FromMinutes(70)), Banco("B", TimeSpan.FromHours(2)), Banco("C", TimeSpan.FromHours(3))]);

        Assert.Equal("C com 3 h de atraso (e mais 2 transmissoras)", resultado.Motivo);
    }

    [Fact]
    public void A_falta_de_instancia_vence_o_descarte_e_o_atraso()
    {
        Assert.Equal("Nenhuma instância de coleta ativa (e mais 1 transmissora)", Calcular(0, 0, Banco("Banco Lento", TimeSpan.FromHours(2))).Motivo);
        Assert.Equal("Nenhuma instância de coleta ativa (e mais 1 caso)", Calcular(0, 1).Motivo);
        Assert.Equal("Nenhuma instância de coleta ativa (e mais 2 casos)", Calcular(0, 2, Banco("Banco Lento", TimeSpan.FromHours(2))).Motivo);
    }

    [Fact]
    public void O_atraso_amarelo_vence_a_taxa_amarela_e_a_maior_taxa_vence()
    {
        var atraso = Calcular(linhas: [Banco("A", coletas: 10, falhas: 9), Banco("B", TimeSpan.FromMinutes(16))]);
        var taxa = Calcular(linhas: [Banco("A", coletas: 100, falhas: 6), Banco("B", coletas: 100, falhas: 30)]);

        Assert.Equal("B com 16 min de atraso (e mais 1 transmissora)", atraso.Motivo);
        Assert.Equal("B com 30% de erro na última hora (e mais 1 transmissora)", taxa.Motivo);
    }

    [Fact]
    public void Os_limites_sao_exclusivos()
    {
        Assert.Equal(Cor.Amarelo, Calcular(linhas: Banco("A", TimeSpan.FromMinutes(60))).Cor);
        Assert.Equal(Cor.Verde, Calcular(linhas: Banco("A", TimeSpan.FromMinutes(15))).Cor);
        Assert.Equal(Cor.Verde, Calcular(linhas: Banco("A", coletas: 100, falhas: 5)).Cor);
    }

    [Fact]
    public void A_taxa_e_o_atraso_da_linha()
    {
        Assert.Equal(0, Banco("A").TaxaDeErro);
        Assert.Equal(0.25, Banco("A", coletas: 4, falhas: 1).TaxaDeErro);
        Assert.Equal(TimeSpan.Zero, Banco("A").Atraso(Agora));
        Assert.Equal(TimeSpan.Zero, new LinhaDaTransmissora("a", "A", MaisAntigoEm: Agora.AddMinutes(1)).Atraso(Agora));
    }

    [Theory]
    [InlineData(20, "20 min")]
    [InlineData(120, "2 h")]
    [InlineData(70, "1 h 10 min")]
    [InlineData(0, "0 min")]
    public void A_duracao_em_horas_e_minutos(int minutos, string texto)
    {
        Assert.Equal(texto, Semaforo.Duracao(TimeSpan.FromMinutes(minutos)));
    }

    [Theory]
    [InlineData(Cor.Verde, "verde")]
    [InlineData(Cor.Amarelo, "amarelo")]
    [InlineData(Cor.Vermelho, "vermelho")]
    public void O_texto_da_cor(Cor cor, string texto)
    {
        Assert.Equal(texto, cor.Texto());
    }

    [Fact]
    public void Os_limites_do_semaforo_sao_validados()
    {
        Assert.Empty(LimitesDoSemaforo.Padrao.Validar("S"));
        var invalidos = new LimitesDoSemaforo(TimeSpan.FromMinutes(10), TimeSpan.Zero, 1).Validar("S");
        Assert.Contains(invalidos, f => f.Contains("AtrasoAmarelo", StringComparison.Ordinal));
        Assert.Contains(invalidos, f => f.Contains("TaxaDeErroAmarela", StringComparison.Ordinal));
        Assert.Single(new LimitesDoSemaforo(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10), 0.05).Validar("S"));
        Assert.Single(new LimitesDoSemaforo(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(10), 0).Validar("S"));
    }

    [Theory]
    [InlineData(30, null, true)]
    [InlineData(120, null, true)]
    [InlineData(180, null, false)]
    [InlineData(10, 5, false)]
    public void A_instancia_e_ativa_com_sinal_recente_e_sem_parada(int segundos, int? paradaHaSegundos, bool ativa)
    {
        var instancia = new Instancia("i", "h", [Papeis.Coleta], Agora.AddHours(-1), Agora.AddSeconds(-segundos), ParadaEm: paradaHaSegundos is { } p ? Agora.AddSeconds(-p) : null);

        Assert.Equal(ativa, instancia.Ativa(Agora));
        Assert.Equal(("i", "h"), (instancia.Id, instancia.Host));
        Assert.True(instancia.TemPapel("COLETA"));
        Assert.False(instancia.TemPapel(Papeis.Gateway));
    }
}
