using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Agendamento;

/// <summary>O próximo vencimento (T036, FR-019) e a elegibilidade do claim (T044, FR-016).</summary>
public class VencimentoEElegibilidadeTests
{
    private static readonly DateTimeOffset Agora = new(2026, 1, 31, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("P1D", "2026-02-01T10:00:00+00:00")]
    [InlineData("P6D", "2026-02-06T10:00:00+00:00")]
    [InlineData("P7D", "2026-02-07T10:00:00+00:00")]
    [InlineData("P1M", "2026-02-28T10:00:00+00:00")]
    public void O_proximo_vencimento_soma_a_periodicidade(string periodicidade, string esperado)
    {
        Assert.Equal(DateTimeOffset.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture), Vencimento.Proximo(Agora, periodicidade));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("P")]
    [InlineData("PD")]
    [InlineData("1D")]
    [InlineData("P1H")]
    [InlineData("P0D")]
    [InlineData("P367D")]
    [InlineData("P-1D")]
    [InlineData("PxD")]
    public void Periodicidade_invalida_e_recusada(string? periodicidade)
    {
        Assert.False(Vencimento.Valida(periodicidade));
        Assert.Throws<ArgumentException>(() => Vencimento.Proximo(Agora, periodicidade!));
    }

    private static SituacaoDoFluxo Elegivel() => new()
    {
        Estado = EstadosDoFluxo.Ativo,
        ConsentimentoAutorizado = true,
        RecursoDisponivel = true,
        ExpiraEm = Agora.AddDays(1),
        ProximoVencimento = Agora,
        LeaseAte = Agora,
    };

    [Fact]
    public void Todas_as_condicoes_juntas_incluem_o_fluxo()
    {
        Assert.True(Elegibilidade.PodeSerPego(Elegivel(), Agora));
        Assert.True(Elegibilidade.PodeSerPego(Elegivel() with { ExpiraEm = null, LeaseAte = null }, Agora));
    }

    public static TheoryData<string, SituacaoDoFluxo> CadaCondicao => new()
    {
        { "desligado", Elegivel() with { Estado = EstadosDoFluxo.Desligado } },
        { "bloqueado", Elegivel() with { Estado = EstadosDoFluxo.Bloqueado } },
        { "em quarentena", Elegivel() with { Estado = EstadosDoFluxo.EmQuarentena } },
        { "consentimento não autorizado", Elegivel() with { ConsentimentoAutorizado = false } },
        { "recurso indisponível", Elegivel() with { RecursoDisponivel = false } },
        { "consentimento vencido", Elegivel() with { ExpiraEm = Agora } },
        { "fluxo ainda não vencido", Elegivel() with { ProximoVencimento = Agora.AddSeconds(1) } },
        { "lease válido", Elegivel() with { LeaseAte = Agora.AddSeconds(1) } },
    };

    [Theory]
    [MemberData(nameof(CadaCondicao), DisableDiscoveryEnumeration = true)]
    public void Cada_condicao_exclui_o_fluxo_sozinha(string condicao, SituacaoDoFluxo fluxo)
    {
        Assert.False(Elegibilidade.PodeSerPego(fluxo, Agora), condicao);
    }

    [Fact]
    public void Na_fila_nao_olha_o_vencimento_nem_o_lease()
    {
        Assert.True(Elegibilidade.NaFila(Elegivel() with { ProximoVencimento = Agora.AddDays(1), LeaseAte = Agora.AddDays(1) }, Agora));
    }

    [Fact]
    public void A_elegibilidade_exige_o_fluxo()
    {
        Assert.Throws<ArgumentNullException>(() => Elegibilidade.NaFila(null!, Agora));
        Assert.Throws<ArgumentNullException>(() => Elegibilidade.PodeSerPego(null!, Agora));
    }
}
