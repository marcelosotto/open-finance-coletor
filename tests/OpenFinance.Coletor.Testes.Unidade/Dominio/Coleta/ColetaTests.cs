using System.Text.Json;
using OpenFinance.Coletor.Dominio.Coleta;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Coleta;

/// <summary>A janela, as rotas, a próxima página, os desfechos e os limites da coleta (T005).</summary>
public class ColetaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 22);
    private static readonly RotaDoFluxo Transacoes = RotasDaColeta.Para("contas", "transacoes")!;

    [Theory]
    [InlineData(null, "/accounts/{accountId}/transactions", "2025-11-22")]
    [InlineData("2026-11-19", "/accounts/{accountId}/transactions-current", "2026-11-19")]
    [InlineData("2026-11-16", "/accounts/{accountId}/transactions-current", "2026-11-16")]
    [InlineData("2026-11-15", "/accounts/{accountId}/transactions", "2026-11-15")]
    [InlineData("2026-10-01", "/accounts/{accountId}/transactions", "2026-10-01")]
    public void A_janela_sai_da_data_coberta(string? coberta, string caminho, string de)
    {
        var janela = CalculoDaJanela.Calcular(Transacoes, coberta is null ? null : DateOnly.Parse(coberta, System.Globalization.CultureInfo.InvariantCulture), Hoje);

        Assert.Equal(new Janela(caminho, DateOnly.Parse(de, System.Globalization.CultureInfo.InvariantCulture), Hoje), janela);
    }

    [Fact]
    public void Faturas_nao_tem_variante_recente_e_pagamentos_sao_uma_foto()
    {
        var faturas = RotasDaColeta.Para("cartao", "faturas")!;
        Assert.Equal("/accounts/{creditCardAccountId}/bills", CalculoDaJanela.Calcular(faturas, Hoje.AddDays(-1), Hoje).Caminho);
        Assert.Equal(("fromDueDate", "toDueDate"), (faturas.FiltroDe, faturas.FiltroAte));

        var pagamentos = RotasDaColeta.Para("emprestimo", "pagamentos")!;
        Assert.Equal(new Janela("/contracts/{contractId}/payments", null, null), CalculoDaJanela.Calcular(pagamentos, null, Hoje));
        Assert.False(pagamentos.Paginada);
    }

    [Fact]
    public void As_rotas_cobrem_a_tabela_e_preenchem_o_recurso()
    {
        Assert.Equal("fromTransactionDate", RotasDaColeta.Para("cartao", "transacoes")!.FiltroDe);
        Assert.Equal("resources", RotasDaColeta.Para("recursos", "recursos")!.Api);
        Assert.Null(RotasDaColeta.Para("contas", "saldos"));
        Assert.Equal("/accounts/a%3Ab/transactions", RotasDaColeta.Preencher(Transacoes.Caminho, "accountId", "a:b"));
        Assert.Equal("/resources", RotasDaColeta.Preencher("/resources", null, "x"));
        Assert.Throws<ArgumentNullException>(() => RotasDaColeta.Preencher(null!, null, "x"));
        Assert.Throws<ArgumentNullException>(() => CalculoDaJanela.Calcular(null!, null, Hoje));
    }

    [Theory]
    [InlineData("{\"data\":[],\"links\":{},\"meta\":{}}", true)]
    [InlineData("{\"data\":{\"paidInstalments\":3}}", true)]
    [InlineData("", false)]
    [InlineData("não é json", false)]
    [InlineData("[]", false)]
    [InlineData("{\"links\":{}}", false)]
    [InlineData("{\"data\":null}", false)]
    [InlineData("{\"data\":\"x\"}", false)]
    public void So_um_json_com_data_serve_como_pagina(string corpo, bool serve)
    {
        Assert.Equal(serve, LeituraDaPagina.TemDados(System.Text.Encoding.UTF8.GetBytes(corpo)));
    }

    [Fact]
    public void O_dia_de_hoje_e_o_de_brasilia()
    {
        Assert.Equal(new DateOnly(2026, 11, 21), FusoDaColeta.Hoje(new DateTimeOffset(2026, 11, 22, 2, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("https://api.bancoestavel.exemplo/open-banking/accounts/v2/accounts/c1/transactions?page=2&pagination-key=k1", "/open-banking/accounts/v2/accounts/c1/transactions?page=2&pagination-key=k1")]
    [InlineData("/banco-estavel/open-banking/accounts/v2/accounts?pagination-key=k1", "/open-banking/accounts/v2/accounts?pagination-key=k1")]
    [InlineData("/open-banking/resources/v3/resources?page=3", "/open-banking/resources/v3/resources?page=3")]
    [InlineData("https://api.bancoestavel.exemplo/outra/coisa", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void O_next_vai_ao_proxy_com_o_mesmo_caminho_e_consulta(string? next, string? esperado)
    {
        Assert.Equal(esperado, ProximaPagina.ParaOProxy(next));
    }

    [Fact]
    public void A_leitura_da_pagina_traz_registros_identificadores_total_e_next()
    {
        var pagina = Ler("""{"data":[{"transactionId":"t1"},{"transactionId":"t2"},{"outro":1}],"meta":{"totalRecords":2500,"totalPages":3},"links":{"next":"/x/open-banking/a?k=2"}}""");

        Assert.Equal((3, 2500, 3, "/x/open-banking/a?k=2"), (pagina.Registros, pagina.TotalDeclarado, pagina.PaginasDeclaradas, pagina.Next));
        Assert.Equal(["t1", "t2"], pagina.Identificadores);
    }

    [Theory]
    [InlineData("""{"data":{"contractId":"c1"}}""", 1)]
    [InlineData("""{"data":[]}""", 0)]
    [InlineData("""{"data":"x","meta":"y","links":"z"}""", 0)]
    [InlineData("""[1]""", 0)]
    [InlineData("""{"meta":{"totalRecords":"muitos"},"links":{"next":""}}""", 0)]
    [InlineData("""{"data":[1,{"transactionId":"  "},{"transactionId":7}],"meta":{"totalRecords":1.5}}""", 3)]
    public void Fotos_e_paginas_fora_do_formato_sao_lidas_sem_erro(string json, int registros)
    {
        var pagina = Ler(json);

        Assert.Equal(registros, pagina.Registros);
        Assert.Null(pagina.Next);
        Assert.Null(pagina.TotalDeclarado);
    }

    [Fact]
    public void Cada_desfecho_tem_o_seu_proximo_vencimento()
    {
        var agora = new DateTimeOffset(2026, 11, 22, 15, 0, 0, TimeSpan.Zero);
        var dezembro = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(-3));

        Assert.Null(DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.Sucesso, agora));
        Assert.Equal(dezembro, DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.SemCota, agora));
        Assert.Equal(dezembro, DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.LimiteMensal, agora));
        Assert.Equal(agora.AddSeconds(30), DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.AguardandoRetry, agora, TimeSpan.FromSeconds(30)));
        Assert.Equal(agora.AddSeconds(60), DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.AguardandoRetry, agora));
        Assert.Equal(agora.AddMinutes(5), DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.Timeout, agora));
    }

    [Theory]
    [InlineData(1_000_000, 2_500)]
    [InlineData(1_000_001, 5_000)]
    [InlineData(2_000_000, 5_000)]
    [InlineData(3_000_000, 8_000)]
    [InlineData(6_000_000, 10_000)]
    [InlineData(6_000_001, 12_000)]
    [InlineData(8_000_000, 12_000)]
    [InlineData(8_000_001, 14_000)]
    public void O_tpm_da_alta_segue_as_faixas_do_qca(long qca, int tpm)
    {
        Assert.Equal(tpm, FaixaDeTpm.Alta(qca));
    }

    [Fact]
    public void O_teto_por_minuto_usa_a_fracao_e_o_freio()
    {
        Assert.Equal(900, FaixaDeTpm.Teto(1_000, 0.9));
        Assert.Equal(450, FaixaDeTpm.Teto(1_000, 0.9, 0.5));
        Assert.Equal(1, FaixaDeTpm.Teto(1, 0.1));
    }

    [Fact]
    public void O_mes_da_cota_e_o_civil_de_brasilia()
    {
        Assert.Equal("202611", MesDaCota.Chave(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(-3)), MesDaCota.InicioDoMesSeguinte(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("P1D", 30)]
    [InlineData("P6D", 5)]
    [InlineData("P7D", 5)]
    [InlineData("P1M", 1)]
    public void A_periodicidade_agenda_coletas_no_mes(string periodicidade, int coletas)
    {
        Assert.Equal(coletas, TetosDaCota.ColetasNoMes(periodicidade));
    }

    [Fact]
    public void Os_tetos_e_a_periodicidade_contra_a_cota()
    {
        Assert.Equal(6, TetosDaCota.DaColeta(30, 0.2));
        Assert.Equal(21, TetosDaCota.DaInstituicao(30, 0.7));
        Assert.False(TetosDaCota.Cabe("P1D", 8, 0.2));
        Assert.True(TetosDaCota.Cabe("P1M", 8, 0.2));
        Assert.True(TetosDaCota.Cabe("P1D", null, 0.2));
        Assert.Throws<ArgumentNullException>(() => TetosDaCota.ColetasNoMes(null!));
    }

    private static ResumoDaPagina Ler(string json)
    {
        using var documento = JsonDocument.Parse(json);
        return LeituraDaPagina.Ler(documento.RootElement, "transactionId");
    }
}
