using System.Text;
using OpenFinance.Coletor.Dominio.Coleta;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Coleta;

/// <summary>O 202 no prazo de preparação (RN46b), o corpo guardado na última falha (RN96) e as frases do zoom (RN95).</summary>
public class ZoomDosErrosTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 3, 22, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Em_preparacao_nao_conta_falha_e_usa_o_vencimento_da_execucao()
    {
        Assert.False(PoliticaDeDesfecho.ContaFalha(DesfechoDaColeta.EmPreparacao));

        var reacao = PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.EmPreparacao, 2, Agora, Agora.AddSeconds(45), 0);

        Assert.Equal(2, reacao.FalhasSeguidas);
        Assert.Equal(Agora.AddSeconds(45), reacao.ProximoVencimento);
        Assert.Null(reacao.EstadoNovo);
    }

    [Fact]
    public void Em_preparacao_sem_vencimento_volta_na_espera_minima()
    {
        var reacao = PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.EmPreparacao, 0, Agora, null, 0);

        Assert.Equal(Agora + PreparacaoDosRecursos.EsperaMinima, reacao.ProximoVencimento);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(299, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void O_prazo_do_202_e_de_5_minutos_desde_a_criacao_do_fluxo(int segundos, bool noPrazo)
    {
        Assert.Equal(noPrazo, PreparacaoDosRecursos.NoPrazo(Agora.AddSeconds(-segundos), Agora));
    }

    [Fact]
    public void Sem_a_criacao_do_fluxo_o_202_esta_fora_do_prazo()
    {
        Assert.False(PreparacaoDosRecursos.NoPrazo(null, Agora));
    }

    [Theory]
    [InlineData(5, 30)]
    [InlineData(45, 45)]
    [InlineData(90, 90)]
    [InlineData(200, 120)]
    public void A_espera_cresce_com_o_tempo_desde_a_criacao_entre_30_s_e_2_min(int passados, int espera)
    {
        Assert.Equal(TimeSpan.FromSeconds(espera), PreparacaoDosRecursos.Espera(Agora.AddSeconds(-passados), Agora));
    }

    [Fact]
    public void O_envelope_de_erro_oficial_e_guardado()
    {
        const string envelope = """{"errors":[{"code":"INTERNAL_ERROR","title":"Erro interno","detail":"Falha simulada"}],"meta":{"requestDateTime":"2026-12-03T22:00:00Z"}}""";

        var (corpo, truncado, motivo) = CorpoDaFalha.Guardar(true, Encoding.UTF8.GetBytes(envelope), false);

        Assert.Equal(envelope, corpo);
        Assert.False(truncado);
        Assert.Null(motivo);
    }

    [Fact]
    public void Um_corpo_de_dados_nunca_e_guardado()
    {
        var (corpo, _, motivo) = CorpoDaFalha.Guardar(true, Encoding.UTF8.GetBytes("""{"data":[{"transactionId":"t-1","amount":"10.00"}]}"""), false);

        Assert.Null(corpo);
        Assert.Equal(CorpoDaFalha.ForaDoEnvelope, motivo);
    }

    [Fact]
    public void Sem_resposta_vazio_e_acima_do_teto_dizem_o_motivo()
    {
        Assert.Equal(CorpoDaFalha.SemResposta, CorpoDaFalha.Guardar(false, ReadOnlyMemory<byte>.Empty, false).Motivo);
        Assert.Equal(CorpoDaFalha.Vazio, CorpoDaFalha.Guardar(true, ReadOnlyMemory<byte>.Empty, false).Motivo);
        Assert.Equal(CorpoDaFalha.AcimaDoTeto, CorpoDaFalha.Guardar(true, Encoding.UTF8.GetBytes("""{"errors":[]}"""), true).Motivo);
    }

    [Fact]
    public void O_envelope_grande_e_cortado_em_4_KB_sem_quebrar_um_caractere()
    {
        var detalhe = new string('é', 5000);
        var envelope = Encoding.UTF8.GetBytes($$"""{"errors":[{"code":"X","title":"t","detail":"{{detalhe}}"}]}""");

        var (corpo, truncado, _) = CorpoDaFalha.Guardar(true, envelope, false);

        Assert.True(truncado);
        Assert.True(Encoding.UTF8.GetByteCount(corpo!) <= CorpoDaFalha.Teto);
        Assert.DoesNotContain('�', corpo!);
    }

    [Theory]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "500", "RN50", "500")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "202", "RN46b", "depois dos 5 minutos")]
    [InlineData(DesfechoDaColeta.EmPreparacao, "202", "RN46b", "Não é falha")]
    [InlineData(DesfechoDaColeta.Timeout, "timeout", "RN44", "15 s")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "529", "RN38", "529")]
    [InlineData(DesfechoDaColeta.RecursoIndisponivelTemporario, "STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE", "RN53", "24 h")]
    [InlineData(DesfechoDaColeta.SemCota, "sem_cota", "RN34", "mês seguinte")]
    [InlineData(DesfechoDaColeta.AguardandoRetry, "aguardando_retry", "RN36", "Retry-After")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "resposta_sem_dados", "RN46a", "sem o campo data")]
    [InlineData(DesfechoDaColeta.NaoAutorizado, "401", "RN52", "bloqueado")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "418", "RN50", "418")]
    public void Cada_erro_tem_uma_frase_e_a_regra(string desfecho, string codigo, string regra, string trecho)
    {
        var explicacao = ExplicacaoDoErro.Para(desfecho, codigo);

        Assert.Equal(regra, explicacao.Regra);
        Assert.Contains(trecho, explicacao.Frase, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DesfechoDaColeta.Sucesso, null, "RN51")]
    [InlineData(DesfechoDaColeta.LimiteMensal, "limite_mensal", "RN37")]
    [InlineData(DesfechoDaColeta.RecursoIndisponivelTemporario, null, "RN53")]
    [InlineData(DesfechoDaColeta.RecursoIndisponivel, "STATUS_RESOURCE_UNAVAILABLE", "RN53")]
    [InlineData(DesfechoDaColeta.FalhaNoEnvio, "falha_no_envio", "RN63")]
    [InlineData(DesfechoDaColeta.PaginacaoRecusada, "PAGINATION_KEY", "RN43")]
    [InlineData(DesfechoDaColeta.ParametroInvalido, "PARAMETRO_INVALIDO", "RN54")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "rede", "RN44")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "teto_da_paginacao", "RN42")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "next_fora_do_formato", "RN41")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "token_do_proxy_recusado", "RN50")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "consentimento_inativo", "RN50")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "rota_desconhecida", "RN91")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "operacao_fora_do_catalogo", "RN91")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "403", "RN53")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "503", "RN50")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, "abc", "RN50")]
    [InlineData(DesfechoDaColeta.FalhaTransitoria, null, "RN50")]
    [InlineData("desfecho_novo", null, "RN50")]
    public void Todo_desfecho_e_codigo_tem_frase_e_regra(string desfecho, string? codigo, string regra)
    {
        var explicacao = ExplicacaoDoErro.Para(desfecho, codigo);

        Assert.Equal(regra, explicacao.Regra);
        Assert.False(string.IsNullOrWhiteSpace(explicacao.Frase));
    }

    [Fact]
    public void A_espera_sem_a_criacao_ou_com_o_relogio_atras_e_a_minima()
    {
        Assert.Equal(PreparacaoDosRecursos.EsperaMinima, PreparacaoDosRecursos.Espera(null, Agora));
        Assert.Equal(PreparacaoDosRecursos.EsperaMinima, PreparacaoDosRecursos.Espera(Agora.AddMinutes(1), Agora));
    }

    [Fact]
    public void O_corte_recua_quando_o_byte_do_teto_e_meio_caractere()
    {
        // O prefixo tem 23 bytes, e cada "é" tem 2: o byte 4.096 cai na segunda metade de um "é".
        const string prefixo = "{\"errors\":[{\"detail\":\"x";
        var texto = prefixo + new string('é', 2200) + "\"}]}";
        var bytes = Encoding.UTF8.GetBytes(texto);
        Assert.Equal(0x80, bytes[CorpoDaFalha.Teto] & 0xC0);

        var (corpo, truncado, _) = CorpoDaFalha.Guardar(true, bytes, false);

        Assert.True(truncado);
        Assert.Equal(CorpoDaFalha.Teto - 1, Encoding.UTF8.GetByteCount(corpo!));
    }

    [Fact]
    public void A_frase_do_500_fala_da_repeticao_do_backoff_e_da_quarentena()
    {
        var frase = ExplicacaoDoErro.Para(DesfechoDaColeta.FalhaTransitoria, "500").Frase;

        Assert.Contains("até 3 vezes", frase, StringComparison.Ordinal);
        Assert.Contains("5 min, 30 min, 2 h, 6 h e 24 h", frase, StringComparison.Ordinal);
        Assert.Contains("quarentena", frase, StringComparison.Ordinal);
    }
}
