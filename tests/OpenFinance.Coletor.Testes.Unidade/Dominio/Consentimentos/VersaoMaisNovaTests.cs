using OpenFinance.Coletor.Dominio.Consentimentos;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Consentimentos;

/// <summary>Vale só a versão mais nova, e a rejeição é final (T008, FR-003).</summary>
public class VersaoMaisNovaTests
{
    private static Consentimento Versao(string estado, DateTimeOffset atualizadoEm) =>
        LeituraDoConsentimento.LerObjeto(Fixtures.Json(Fixtures.Mariana(estado, atualizadoEm)), Fixtures.Pseudonimizacao()).Consentimento!;

    [Fact]
    public void Sem_versao_gravada_grava()
    {
        Assert.Equal(DecisaoDaVersao.Gravar, VersaoMaisNova.Decidir(null, Versao(EstadosDoConsentimento.Autorizado, Fixtures.Base)));
    }

    [Fact]
    public void A_versao_mais_nova_substitui()
    {
        var gravada = new VersaoGravada(Fixtures.Base, EstadosDoConsentimento.AguardandoAutorizacao);

        Assert.Equal(DecisaoDaVersao.Gravar, VersaoMaisNova.Decidir(gravada, Versao(EstadosDoConsentimento.Autorizado, Fixtures.Base.AddMinutes(1))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_versao_igual_ou_mais_antiga_nao_muda_nada(int minutos)
    {
        var gravada = new VersaoGravada(Fixtures.Base, EstadosDoConsentimento.Rejeitado);

        Assert.Equal(DecisaoDaVersao.SemMudanca, VersaoMaisNova.Decidir(gravada, Versao(EstadosDoConsentimento.Autorizado, Fixtures.Base.AddMinutes(minutos))));
    }

    [Fact]
    public void Authorised_mais_novo_depois_de_rejected_fica_fora_do_contrato()
    {
        var gravada = new VersaoGravada(Fixtures.Base, EstadosDoConsentimento.Rejeitado);

        Assert.Equal(DecisaoDaVersao.ForaDoContrato, VersaoMaisNova.Decidir(gravada, Versao(EstadosDoConsentimento.Autorizado, Fixtures.Base.AddMinutes(1))));
    }

    [Fact]
    public void Rejected_mais_novo_depois_de_rejected_grava()
    {
        var gravada = new VersaoGravada(Fixtures.Base, EstadosDoConsentimento.Rejeitado);

        Assert.Equal(DecisaoDaVersao.Gravar, VersaoMaisNova.Decidir(gravada, Versao(EstadosDoConsentimento.Rejeitado, Fixtures.Base.AddMinutes(1))));
    }

    [Fact]
    public void A_decisao_exige_a_versao_nova()
    {
        Assert.Throws<ArgumentNullException>(() => VersaoMaisNova.Decidir(null, null!));
    }
}
