using OpenFinance.Coletor.Dominio.Agendamento;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Agendamento;

/// <summary>O lease e as regras do agendador (T048, FR-016, FR-017, FR-020).</summary>
public class LeaseTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void O_lease_vale_ate_o_fim_e_e_da_mesma_posse_so_com_dono_e_numero()
    {
        var lease = new Lease("a", 3, Agora.AddMinutes(2));

        Assert.True(lease.ValidoEm(Agora));
        Assert.False(lease.ValidoEm(Agora.AddMinutes(2)));
        Assert.True(lease.Mesma("a", 3));
        Assert.False(lease.Mesma("a", 4));
        Assert.False(lease.Mesma("b", 3));
        Assert.False(lease.Mesma(null, 3));
    }

    [Fact]
    public void As_regras_padrao_sao_validas()
    {
        var regras = new RegrasDoAgendamento();

        Assert.Empty(regras.Validar("Coletor:Agendamento"));
        Assert.Equal(50, regras.Teto);
        Assert.Equal(TimeSpan.FromMinutes(2), regras.Lease);
        Assert.Equal(TimeSpan.FromSeconds(30), regras.Renovacao);
        Assert.Equal(TimeSpan.FromSeconds(5), regras.Espera);
    }

    public static TheoryData<string, RegrasDoAgendamento> Invalidas => new()
    {
        { "Teto", new RegrasDoAgendamento { Teto = 0 } },
        { "Teto", new RegrasDoAgendamento { Teto = 1001 } },
        { "Renovacao", new RegrasDoAgendamento { Lease = TimeSpan.Zero } },
        { "Renovacao", new RegrasDoAgendamento { Renovacao = TimeSpan.Zero } },
        { "Renovacao", new RegrasDoAgendamento { Renovacao = TimeSpan.FromMinutes(1.5) } },
        { "Espera", new RegrasDoAgendamento { Espera = TimeSpan.Zero } },
        { "Espera", new RegrasDoAgendamento { Supervisao = TimeSpan.Zero } },
        { "Concorrencia", new RegrasDoAgendamento { Concorrencia = 0 } },
        { "Concorrencia", new RegrasDoAgendamento { Concorrencia = 65 } },
    };

    [Theory]
    [MemberData(nameof(Invalidas), DisableDiscoveryEnumeration = true)]
    public void Uma_regra_invalida_e_nomeada(string campo, RegrasDoAgendamento regras)
    {
        Assert.Contains(regras.Validar("Coletor:Agendamento"), f => f.Contains($"Coletor:Agendamento:{campo}", StringComparison.Ordinal));
    }
}
