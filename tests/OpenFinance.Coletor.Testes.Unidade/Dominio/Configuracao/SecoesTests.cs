using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Configuracao;

/// <summary>A validação das seções, o ETag e o cursor da API de operação (T003).</summary>
public class SecoesTests
{
    private static readonly string[] Canais = ["plataforma-de-alertas:plantao", "plataforma-de-alertas:time"];

    [Theory]
    [InlineData(20, 70, null)]
    [InlineData(0, 0, null)]
    [InlineData(100, 100, null)]
    [InlineData(80, 70, "tetoDaColetaPct")]
    [InlineData(-1, 70, "tetoDaColetaPct")]
    [InlineData(20, 101, "paradaPeloTotalPct")]
    [InlineData(double.NaN, 70, "tetoDaColetaPct")]
    public void A_cota_vai_de_0_a_100_com_o_teto_ate_a_parada(double teto, double parada, string? campo)
    {
        var erros = ValidacaoDasSecoes.Validar(new ValorDaCota(teto, parada));

        Assert.Equal(campo, erros.Count > 0 ? erros[0].Campo : null);
    }

    [Theory]
    [InlineData(new[] { "GET" }, 200, 299, null)]
    [InlineData(new[] { "GET", "POST", "PUT", "DELETE", "PATCH" }, 100, 599, null)]
    [InlineData(new string[0], 200, 299, "metodos")]
    [InlineData(new[] { "HEAD" }, 200, 299, "metodos")]
    [InlineData(new[] { "GET" }, 99, 299, "statusDe")]
    [InlineData(new[] { "GET" }, 200, 600, "statusAte")]
    [InlineData(new[] { "GET" }, 300, 200, "statusDe")]
    public void O_filtro_tem_metodos_conhecidos_e_faixa_de_status(string[] metodos, int de, int ate, string? campo)
    {
        var erros = ValidacaoDasSecoes.Validar(new ValorDoFiltroMqd(metodos, de, ate, true, true));

        Assert.Equal(campo, erros.Count > 0 ? erros[0].Campo : null);
    }

    [Fact]
    public void O_filtro_sem_lista_de_metodos_e_recusado()
    {
        Assert.Equal("metodos", ValidacaoDasSecoes.Validar(new ValorDoFiltroMqd(null!, 200, 299, true, true)).Single().Campo);
    }

    [Theory]
    [InlineData(60, 15, 5, null)]
    [InlineData(60, 60, 5, "amareloAtrasoMinutos")]
    [InlineData(0, 15, 5, "vermelhoAtrasoMinutos")]
    [InlineData(60, 0, 5, "amareloAtrasoMinutos")]
    [InlineData(60, 15, 0, "amareloTaxaDeErroPct")]
    [InlineData(60, 15, 100, "amareloTaxaDeErroPct")]
    [InlineData(60, 15, double.NaN, "amareloTaxaDeErroPct")]
    public void O_semaforo_tem_o_amarelo_abaixo_do_vermelho(int vermelho, int amarelo, double taxa, string? campo)
    {
        var erros = ValidacaoDasSecoes.Validar(new ValorDoSemaforo(vermelho, amarelo, taxa));

        Assert.Equal(campo, erros.Count > 0 ? erros[0].Campo : null);
    }

    [Theory]
    [InlineData(120, 50, 0.9, 15, null)]
    [InlineData(1, 1, 1, 1, null)]
    [InlineData(0, 50, 0.9, 15, "leaseSegundos")]
    [InlineData(120, 0, 0.9, 15, "tetoPorClaim")]
    [InlineData(120, 50, 1.1, 15, "fracaoDoTpm")]
    [InlineData(120, 50, 0, 15, "fracaoDoTpm")]
    [InlineData(120, 50, double.NaN, 15, "fracaoDoTpm")]
    [InlineData(120, 50, 0.9, 16, "timeoutSegundos")]
    [InlineData(120, 50, 0.9, 0, "timeoutSegundos")]
    public void A_coleta_tem_fracao_ate_1_e_timeout_ate_15(int lease, int teto, double fracao, int timeout, string? campo)
    {
        var erros = ValidacaoDasSecoes.Validar(new ValorDaColeta(lease, teto, fracao, timeout));

        Assert.Equal(campo, erros.Count > 0 ? erros[0].Campo : null);
    }

    [Fact]
    public void Os_destinos_so_aceitam_canais_conhecidos()
    {
        Assert.Empty(ValidacaoDasSecoes.Validar(new ValorDosDestinos([Canais[0]], [], [Canais[1]]), Canais));
        Assert.Equal("amarelo", ValidacaoDasSecoes.Validar(new ValorDosDestinos([], ["canal-que-nao-existe"], []), Canais).Single().Campo);
        Assert.Equal("vermelho", ValidacaoDasSecoes.Validar(new ValorDosDestinos(null!, [], []), Canais).Single().Campo);
        Assert.Equal(2, ValidacaoDasSecoes.Validar(new ValorDosDestinos([Canais[0], "x", "y"], [], []), Canais).Count);
    }

    [Fact]
    public void Os_valores_com_lista_comparam_pelo_conteudo()
    {
        Assert.Equal(new ValorDoFiltroMqd(["GET"], 200, 299, true, true), ValorDoFiltroMqd.Padrao);
        Assert.NotEqual(new ValorDoFiltroMqd(["POST"], 200, 299, true, true), ValorDoFiltroMqd.Padrao);
        Assert.Equal(ValorDoFiltroMqd.Padrao.GetHashCode(), new ValorDoFiltroMqd(["GET"], 200, 299, true, true).GetHashCode());
        Assert.Equal(new ValorDosDestinos([], [], []), ValorDosDestinos.Padrao);
        Assert.NotEqual(new ValorDosDestinos(["a"], [], []), ValorDosDestinos.Padrao);
        Assert.Equal(ValorDosDestinos.Padrao.GetHashCode(), new ValorDosDestinos([], [], []).GetHashCode());
        Assert.False(ValorDoFiltroMqd.Padrao.Equals(null));
        Assert.False(ValorDosDestinos.Padrao.Equals(null));
    }

    [Fact]
    public void As_secoes_conhecidas()
    {
        Assert.Equal(6, Secoes.Todas.Count);
        Assert.True(Secoes.Existe("cota"));
        Assert.False(Secoes.Existe("familias"));
        Assert.False(Secoes.Existe(null));
    }

    [Theory]
    [InlineData("\"7\"", 7L)]
    [InlineData(" \"12\" ", 12L)]
    [InlineData("7", null)]
    [InlineData("W/\"7\"", null)]
    [InlineData("*", null)]
    [InlineData("\"sete\"", null)]
    [InlineData("\"0\"", null)]
    [InlineData("\"\"", null)]
    [InlineData(null, null)]
    public void O_if_match_e_a_versao_entre_aspas(string? texto, long? versao)
    {
        Assert.Equal(versao, EtagDaVersao.Ler(texto));
    }

    [Fact]
    public void O_etag_formata_a_versao()
    {
        Assert.Equal("\"8\"", EtagDaVersao.Formatar(8));
    }

    [Fact]
    public void O_cursor_vai_e_volta_so_na_mesma_rota()
    {
        var cursor = Cursor.Codificar("fluxos", "t:contas:r1/x+y");

        Assert.DoesNotContain('=', cursor);
        Assert.Equal("t:contas:r1/x+y", Cursor.Ler("fluxos", cursor));
        Assert.Null(Cursor.Ler("fluxos", null));
        Assert.Null(Cursor.Ler("fluxos", string.Empty));
        Assert.Throws<CursorInvalidoException>(() => Cursor.Ler("alertas", cursor));
        Assert.Throws<CursorInvalidoException>(() => Cursor.Ler("fluxos", "!!!"));
        Assert.Throws<CursorInvalidoException>(() => Cursor.Ler("fluxos", Cursor.Codificar("fluxos", string.Empty)));
    }

    [Fact]
    public void As_excecoes_tem_mensagem()
    {
        Assert.NotEmpty(new CursorInvalidoException().Message);
        Assert.Equal("x", new CursorInvalidoException("x").Message);
        Assert.NotNull(new CursorInvalidoException("x", new InvalidOperationException()).InnerException);
    }
}
