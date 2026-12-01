using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Fluxos;

/// <summary>A chave do cursor da lista de fluxos pela próxima coleta (agenda da coleta).</summary>
public class PosicaoNaAgendaTests
{
    [Fact]
    public void A_chave_vai_e_volta_com_o_vencimento_em_milissegundos()
    {
        var posicao = new PosicaoNaAgenda(new DateTimeOffset(2026, 11, 30, 10, 42, 30, 123, TimeSpan.Zero), "t:contas:r1|x");

        var chave = posicao.Chave();

        Assert.Equal("1796035350123|t:contas:r1|x", chave);
        Assert.Equal(posicao, PosicaoNaAgenda.Ler(chave));
    }

    [Fact]
    public void Sem_vencimento_a_chave_marca_o_nulo()
    {
        var posicao = new PosicaoNaAgenda(null, "f-1");

        Assert.Equal("-|f-1", posicao.Chave());
        Assert.Equal(posicao, PosicaoNaAgenda.Ler("-|f-1"));
    }

    [Fact]
    public void Vencimento_antes_de_1970_tambem_volta()
    {
        var posicao = new PosicaoNaAgenda(new DateTimeOffset(1969, 12, 31, 23, 59, 59, TimeSpan.Zero), "f-1");

        Assert.Equal(posicao, PosicaoNaAgenda.Ler(posicao.Chave()));
    }

    [Theory]
    [InlineData("f-1")]
    [InlineData("123|")]
    [InlineData("abc|f-1")]
    [InlineData("1.5|f-1")]
    [InlineData("999999999999999999|f-1")]
    [InlineData("-999999999999999999|f-1")]
    [InlineData("|f-1")]
    public void Chave_de_outra_ordem_e_recusada(string chave) =>
        Assert.Throws<CursorInvalidoException>(() => PosicaoNaAgenda.Ler(chave));

    [Fact]
    public void A_ordem_tem_o_nome_do_contrato() => Assert.Equal("proximaColeta", OrdensDaLista.ProximaColeta);
}
