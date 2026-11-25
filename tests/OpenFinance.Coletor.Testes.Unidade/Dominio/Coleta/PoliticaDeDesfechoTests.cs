using System.Text;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Coleta;

/// <summary>A tabela de desfechos do UC07, o backoff da RN50, a quarentena da RN51 e os códigos de erro (T003).</summary>
public class PoliticaDeDesfechoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 30)]
    [InlineData(2, 120)]
    [InlineData(3, 360)]
    [InlineData(4, 1440)]
    [InlineData(9, 1440)]
    [InlineData(-1, 5)]
    public void O_passo_do_backoff_segue_a_contagem_anterior(int falhas, int minutos)
    {
        Assert.Equal(TimeSpan.FromMinutes(minutos), PoliticaDeDesfecho.Espera(falhas));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 30)]
    [InlineData(2, 120)]
    [InlineData(3, 360)]
    public void Uma_falha_transitoria_soma_e_reagenda_pelo_passo(int falhas, int minutos)
    {
        var reacao = PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.FalhaTransitoria, falhas, Agora, null, 0);

        Assert.Equal(new ReacaoAoDesfecho(falhas + 1, Agora.AddMinutes(minutos)), reacao);
    }

    [Theory]
    [InlineData(-1, 0.8)]
    [InlineData(1, 1.2)]
    [InlineData(-5, 0.8)]
    [InlineData(5, 1.2)]
    public void A_variacao_fica_em_mais_ou_menos_vinte_por_cento(double sorteio, double fator)
    {
        var reacao = PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.Timeout, 1, Agora, null, sorteio);

        Assert.Equal(Agora + (TimeSpan.FromMinutes(30) * fator), reacao.ProximoVencimento);
    }

    [Theory]
    [InlineData(DesfechoDaColeta.FalhaTransitoria)]
    [InlineData(DesfechoDaColeta.Timeout)]
    [InlineData(DesfechoDaColeta.PaginacaoRecusada)]
    [InlineData(DesfechoDaColeta.ParametroInvalido)]
    [InlineData("desconhecido")]
    public void A_quinta_falha_leva_a_quarentena(string desfecho)
    {
        var reacao = PoliticaDeDesfecho.Aplicar(desfecho, 4, Agora, null, 0);

        Assert.Equal(new ReacaoAoDesfecho(5, null, EstadosDoFluxo.EmQuarentena, MotivosDoFluxo.FalhasSeguidas), reacao);
        Assert.True(PoliticaDeDesfecho.ContaFalha(desfecho));
    }

    [Fact]
    public void O_sucesso_zera_e_usa_a_periodicidade()
    {
        Assert.Equal(new ReacaoAoDesfecho(0, null), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.Sucesso, 3, Agora, null, 0));
    }

    [Fact]
    public void Os_desfechos_que_nao_contam_falha_mantem_a_contagem()
    {
        var retry = Agora.AddSeconds(30);
        var dezembro = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(-3));

        Assert.Equal(new ReacaoAoDesfecho(2, retry), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.AguardandoRetry, 2, Agora, retry, 0));
        Assert.Equal(new ReacaoAoDesfecho(2, Agora.AddSeconds(60)), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.AguardandoRetry, 2, Agora, null, 0));
        Assert.Equal(new ReacaoAoDesfecho(2, dezembro), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.SemCota, 2, Agora, dezembro, 0));
        Assert.Equal(new ReacaoAoDesfecho(2, dezembro), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.LimiteMensal, 2, Agora, null, 0));
        Assert.Equal(new ReacaoAoDesfecho(2, Agora.AddMinutes(5)), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.FalhaNoEnvio, 2, Agora, null, 0));
        Assert.Equal(new ReacaoAoDesfecho(2, Agora.AddHours(24)), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.RecursoIndisponivelTemporario, 2, Agora, null, 0));
        Assert.Equal(new ReacaoAoDesfecho(0, Agora.AddMinutes(5)), PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.FalhaNoEnvio, -3, Agora, null, 0));
    }

    [Theory]
    [InlineData(DesfechoDaColeta.NaoAutorizado, MotivosDoFluxo.NaoAutorizado)]
    [InlineData(DesfechoDaColeta.RecursoIndisponivel, MotivosDoFluxo.RecursoIndisponivel)]
    public void O_consentimento_sem_validade_e_o_recurso_indisponivel_bloqueiam(string desfecho, string motivo)
    {
        Assert.Equal(new ReacaoAoDesfecho(1, null, EstadosDoFluxo.Bloqueado, motivo), PoliticaDeDesfecho.Aplicar(desfecho, 1, Agora, null, 0));
        Assert.False(PoliticaDeDesfecho.ContaFalha(desfecho));
    }

    [Theory]
    [InlineData(DesfechoDaColeta.Sucesso)]
    [InlineData(DesfechoDaColeta.AguardandoRetry)]
    [InlineData(DesfechoDaColeta.SemCota)]
    [InlineData(DesfechoDaColeta.LimiteMensal)]
    [InlineData(DesfechoDaColeta.FalhaNoEnvio)]
    [InlineData(DesfechoDaColeta.RecursoIndisponivelTemporario)]
    public void Os_desfechos_sem_falha_nao_contam(string desfecho)
    {
        Assert.False(PoliticaDeDesfecho.ContaFalha(desfecho));
    }

    [Theory]
    [InlineData("""{"errors":[{"code":"STATUS_RESOURCE_UNAVAILABLE"},{"code":"OUTRO"}]}""", "STATUS_RESOURCE_UNAVAILABLE,OUTRO", true)]
    [InlineData("""{"errors":[{"title":"x"},"y",{"code":7}]}""", "", true)]
    [InlineData("""{"errors":"x"}""", "", false)]
    [InlineData("""{"type":"urn:proxy"}""", "", false)]
    [InlineData("""[1]""", "", false)]
    [InlineData("nao e json", "", false)]
    [InlineData("", "", false)]
    public void Os_codigos_saem_do_envelope_do_open_finance(string corpo, string codigos, bool envelope)
    {
        var bytes = Encoding.UTF8.GetBytes(corpo);

        Assert.Equal(codigos.Length == 0 ? [] : codigos.Split(','), CodigosDeErro.Ler(bytes));
        Assert.Equal(envelope, CodigosDeErro.TemEnvelopeDoOpenFinance(bytes));
    }

    [Theory]
    [InlineData(CodigosDeErro.RecursoIndisponivel, DesfechoDaColeta.RecursoIndisponivel)]
    [InlineData(CodigosDeErro.RecursoTemporariamenteIndisponivel, DesfechoDaColeta.RecursoIndisponivelTemporario)]
    [InlineData(CodigosDeErro.RecursoPendenteDeAutorizacao, DesfechoDaColeta.RecursoIndisponivelTemporario)]
    [InlineData("FORBIDDEN", null)]
    public void O_403_depende_do_estado_do_recurso(string codigo, string? desfecho)
    {
        Assert.Equal(desfecho, CodigosDeErro.DesfechoDo403(["OUTRO", codigo]));
    }

    [Theory]
    [InlineData(CodigosDeErro.ParametroInvalido, CodigosDeErro.ParametroInvalido)]
    [InlineData(CodigosDeErro.ParametroNaoInformado, CodigosDeErro.ParametroNaoInformado)]
    [InlineData("PAGINATION_KEY", null)]
    public void O_422_de_parametro_e_reconhecido(string codigo, string? esperado)
    {
        Assert.Equal(esperado, CodigosDeErro.ParametroDo422(["OUTRO", codigo]));
    }

    [Fact]
    public void Lista_nula_de_codigos_e_recusada()
    {
        Assert.Throws<ArgumentNullException>(() => CodigosDeErro.DesfechoDo403(null!));
        Assert.Throws<ArgumentNullException>(() => CodigosDeErro.ParametroDo422(null!));
    }
}
