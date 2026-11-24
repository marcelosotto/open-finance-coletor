using System.Reflection;
using NetArchTest.Rules;

namespace OpenFinance.Coletor.Testes.Arquitetura;

/// <summary>As regras de dependência do C4 — Código (US5 cenário 4, G9).</summary>
public class FronteirasTests
{
    private const string Prefixo = "OpenFinance.Coletor.";

    private static readonly string[] Projetos = ["Dominio", "Contrato", "Pseudonimo", "Catalogo", "Captura", "Coleta", "Infra", "Operacao", "Host"];

    private static readonly string[] Bancos = ["MongoDB", "StackExchange.Redis", "ClickHouse", "Microsoft.AspNetCore", "Microsoft.OpenApi"];

    public static TheoryData<string> Isolados => ["Dominio", "Contrato", "Pseudonimo", "Catalogo"];

    [Theory]
    [MemberData(nameof(Isolados))]
    public void Projeto_isolado_nao_depende_de_outro_projeto_do_coletor(string projeto)
    {
        var outros = Projetos
            .Where(p => p != projeto)
            .Select(p => Prefixo + p)
            .ToArray();

        Conferir(projeto, outros);
    }

    [Theory]
    [InlineData("Catalogo")]
    [InlineData("Captura")]
    public void A_biblioteca_nao_puxa_banco_nem_aspnet_nem_openapi(string projeto)
    {
        Conferir(projeto, Bancos);
    }

    [Fact]
    public void A_captura_nao_depende_da_coleta_da_infra_nem_do_dominio()
    {
        Conferir("Captura", [Prefixo + "Coleta", Prefixo + "Infra", Prefixo + "Dominio", Prefixo + "Operacao", Prefixo + "Host"]);
    }

    [Fact]
    public void O_dominio_nao_puxa_banco()
    {
        Conferir("Dominio", Bancos);
    }

    [Fact]
    public void A_operacao_nao_fala_direto_com_os_bancos()
    {
        Conferir("Operacao", ["MongoDB", "StackExchange.Redis", "ClickHouse"]);
    }

    [Fact]
    public void A_regra_aponta_o_tipo_que_viola()
    {
        var resultado = Types.InAssembly(Carregar("Host")).ShouldNot().HaveDependencyOnAny(Prefixo + "Catalogo").GetResult();

        Assert.False(resultado.IsSuccessful);
        Assert.Contains(resultado.FailingTypeNames, nome => nome.StartsWith(Prefixo + "Host", StringComparison.Ordinal));
    }

    private static void Conferir(string projeto, string[] proibidos)
    {
        var resultado = Types.InAssembly(Carregar(projeto)).ShouldNot().HaveDependencyOnAny(proibidos).GetResult();

        Assert.True(
            resultado.IsSuccessful,
            $"{Prefixo}{projeto} depende de {string.Join(", ", proibidos)}: {string.Join(", ", resultado.FailingTypeNames ?? [])}");
    }

    private static Assembly Carregar(string projeto) => Assembly.Load(Prefixo + projeto);
}
