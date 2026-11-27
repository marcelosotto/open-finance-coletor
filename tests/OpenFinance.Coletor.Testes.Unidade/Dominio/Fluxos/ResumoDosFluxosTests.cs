using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Fluxos;

/// <summary>O resumo dos fluxos por transmissora (spec 009, T016, RN94).</summary>
public class ResumoDosFluxosTests
{
    private const string BancoEstavel = "11111111-1111-4111-8111-111111111111";
    private const string BancoLento = "22222222-2222-4222-8222-222222222222";
    private const string BancoAlfa = "44444444-4444-4444-8444-444444444444";
    private static readonly DateTimeOffset Agora = new(2026, 11, 27, 10, 42, 30, TimeSpan.Zero);

    private static ContagemDeFluxos C(long ativos = 0, long desligados = 0, long quarentena = 0, long bloqueados = 0, long vencidos = 0) =>
        new(ativos + desligados + quarentena + bloqueados, ativos, desligados, quarentena, bloqueados, vencidos);

    [Fact]
    public void Junta_as_familias_o_cadastro_e_os_totais()
    {
        var resumo = ResumoDosFluxosCalculo.Montar(
            [
                new GrupoDeFluxos(BancoLento, "contas", C(ativos: 2, bloqueados: 1, vencidos: 2), Agora.AddMinutes(-90).AddSeconds(-20), null),
                new GrupoDeFluxos(BancoEstavel, "contas", C(ativos: 2, quarentena: 1), null, Agora.AddMinutes(-5)),
                new GrupoDeFluxos(BancoEstavel, "cartoes", C(ativos: 1, desligados: 1), null, Agora.AddMinutes(-30)),
            ],
            [new CadastroDaTransmissora(BancoEstavel, "Banco Estável", true), new CadastroDaTransmissora(BancoAlfa, "Banco Alfa", false)],
            Agora);

        Assert.Equal(Agora, resumo.AtualizadoEm);
        Assert.Equal([BancoEstavel, BancoLento, BancoAlfa], resumo.Itens.Select(i => i.OrganisationId));

        var estavel = resumo.Itens.Single(i => i.OrganisationId == BancoEstavel);
        Assert.Equal("Banco Estável", estavel.Nome);
        Assert.True(estavel.Ativa);
        Assert.Equal(new ContagemDeFluxos(5, 3, 1, 1, 0, 0), estavel.Contagem);
        Assert.Equal(["cartoes", "contas"], estavel.Familias.Select(f => f.Familia));
        Assert.Equal(Agora.AddMinutes(-5), estavel.UltimaColetaEm);
        Assert.Null(estavel.VencidoMaisAntigoEm);
        Assert.Equal(0, estavel.AtrasoMinutos);

        var lento = resumo.Itens.Single(i => i.OrganisationId == BancoLento);
        Assert.Equal(BancoLento, lento.Nome);
        Assert.True(lento.Ativa);
        Assert.Equal(90, lento.AtrasoMinutos);
        Assert.Null(lento.UltimaColetaEm);

        var alfa = resumo.Itens.Single(i => i.OrganisationId == BancoAlfa);
        Assert.False(alfa.Ativa);
        Assert.Equal(ContagemDeFluxos.Zero, alfa.Contagem);
        Assert.Empty(alfa.Familias);

        Assert.Equal(new ContagemDeFluxos(8, 5, 1, 1, 1, 2), resumo.Totais);
    }

    [Fact]
    public void Duas_linhas_da_mesma_familia_somam_e_o_vencido_mais_antigo_vence()
    {
        var resumo = ResumoDosFluxosCalculo.Montar(
            [
                new GrupoDeFluxos(BancoLento, "contas", C(ativos: 1, vencidos: 1), Agora.AddMinutes(-10), Agora.AddMinutes(-60)),
                new GrupoDeFluxos(BancoLento, "contas", C(ativos: 1, vencidos: 1), Agora.AddMinutes(-40), Agora.AddMinutes(-2)),
            ],
            [],
            Agora);

        var lento = Assert.Single(resumo.Itens);
        var familia = Assert.Single(lento.Familias);
        Assert.Equal(2, familia.Contagem.Vencidos);
        Assert.Equal(Agora.AddMinutes(-40), lento.VencidoMaisAntigoEm);
        Assert.Equal(40, lento.AtrasoMinutos);
        Assert.Equal(Agora.AddMinutes(-2), lento.UltimaColetaEm);
    }

    [Fact]
    public void Sem_fluxo_nem_cadastro_o_resumo_vem_vazio_com_totais_zero()
    {
        var resumo = ResumoDosFluxosCalculo.Montar([], [], Agora);

        Assert.Empty(resumo.Itens);
        Assert.Equal(ContagemDeFluxos.Zero, resumo.Totais);
    }

    [Fact]
    public void O_atraso_e_zero_sem_vencido_ou_com_vencimento_no_futuro()
    {
        Assert.Equal(0, ResumoDosFluxosCalculo.Atraso(null, Agora));
        Assert.Equal(0, ResumoDosFluxosCalculo.Atraso(Agora.AddMinutes(5), Agora));
        Assert.Equal(0, ResumoDosFluxosCalculo.Atraso(Agora, Agora));
        Assert.Equal(1, ResumoDosFluxosCalculo.Atraso(Agora.AddSeconds(-119), Agora));
    }

    [Fact]
    public void Entradas_nulas_sao_recusadas()
    {
        Assert.Throws<ArgumentNullException>(() => ResumoDosFluxosCalculo.Montar(null!, [], Agora));
        Assert.Throws<ArgumentNullException>(() => ResumoDosFluxosCalculo.Montar([], null!, Agora));
        Assert.Throws<ArgumentNullException>(() => ContagemDeFluxos.Zero.Mais(null!));
    }
}
