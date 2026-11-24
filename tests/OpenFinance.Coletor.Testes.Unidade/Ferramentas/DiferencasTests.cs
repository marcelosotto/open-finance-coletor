using System.Net;
using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Ferramentas;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Ferramentas;

/// <summary>FR-006, UC11.</summary>
public class DiferencasTests
{
    private const string Base = "1111111111111111111111111111111111111111";
    private const string Novo = "2222222222222222222222222222222222222222";

    [Fact]
    public void Novas_alteradas_e_removidas_saem_no_relatorio()
    {
        var anterior = new CatalogoCompacto("dono/specs", Base,
        [
            Fabrica.Op("accounts", "GET", "/accounts", "2.4.0"),
            Fabrica.Op("accounts", "GET", "/accounts/{accountId}", "2.4.0"),
            Fabrica.Op("loans", "GET", "/contracts", "2.6.0"),
        ]);
        var novo = new CatalogoCompacto("dono/specs", Novo,
        [
            Fabrica.Op("accounts", "GET", "/accounts", "2.5.1"),
            Fabrica.Op("accounts", "GET", "/accounts/{accountId}", "2.4.0"),
            Fabrica.Op("funds", "GET", "/investments", "1.1.0"),
        ]);

        var diferenca = ComparadorDeVersoes.Comparar(anterior, novo);
        var markdown = diferenca.ParaMarkdown();

        Assert.True(diferenca.TemMudancas);
        Assert.Contains("## Specs: 1111111 → 2222222", markdown, StringComparison.Ordinal);
        Assert.Contains("### Novas (1)\n- GET funds/investments (1.1.0)", markdown.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("- GET accounts/accounts: 2.4.0 /open-banking/accounts/v2 → 2.5.1 /open-banking/accounts/v2", markdown, StringComparison.Ordinal);
        Assert.Contains("### Removidas (1)", markdown, StringComparison.Ordinal);
        Assert.Contains("- GET loans/contracts (2.6.0)", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Prefixo_diferente_conta_como_alterada()
    {
        var anterior = new CatalogoCompacto("a/b", Base, [Fabrica.Op("accounts", "GET", "/accounts")]);
        var novo = new CatalogoCompacto("a/b", Novo, [Fabrica.Op("accounts", "GET", "/accounts", prefixo: "/open-banking/accounts/v3")]);

        Assert.Single(ComparadorDeVersoes.Comparar(anterior, novo).Alteradas);
    }

    [Fact]
    public void Sem_mudanca_o_relatorio_diz_que_nada_mudou()
    {
        var catalogo = new CatalogoCompacto("a/b", "abc", [Fabrica.Op("accounts", "GET", "/accounts")]);

        var markdown = ComparadorDeVersoes.Comparar(catalogo, catalogo).ParaMarkdown();

        Assert.Contains("## Specs: abc → abc", markdown, StringComparison.Ordinal);
        Assert.Contains("Nenhuma operação nova, alterada ou removida.", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_comando_compara_dois_travamentos_e_escreve_o_resumo()
    {
        using var anterior = new SpecsDeTeste(commit: Base);
        using var novo = new SpecsDeTeste(
            new Dictionary<string, string>
            {
                ["accounts"] = SpecsDeTeste.Yaml("accounts", "2.6.0", "/open-banking/accounts/v2", ("get", "/accounts")),
            },
            Novo);
        var resumo = Path.Combine(novo.Raiz, "resumo.md");
        var saida = new StringWriter();

        var codigo = await Roteador.Executar(
            ["specs", "diferencas", "--base", anterior.Trava, "--novo", novo.Trava, "--resumo", resumo], saida, HandlerFalso.ComStatus(HttpStatusCode.NotFound));

        Assert.Equal(0, codigo);
        var texto = await File.ReadAllTextAsync(resumo);
        Assert.Contains("### Alteradas (1)", texto, StringComparison.Ordinal);
        Assert.Contains("### Removidas (3)", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_os_dois_travamentos_falha()
    {
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["specs", "diferencas", "--base", "a.json"], saida));
        Assert.Contains("informe --base <lock> e --novo <lock>", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Travamento_invalido_falha()
    {
        Assert.Equal(1, await Roteador.Executar(["specs", "diferencas", "--base", "nao-existe.json", "--novo", "outro.json"], new StringWriter()));
    }

    [Fact]
    public async Task Specs_que_nao_baixam_falham_nomeando_o_erro()
    {
        using var specs = new SpecsDeTeste();
        Directory.Delete(specs.PastaDasSpecs, recursive: true);
        var saida = new StringWriter();

        var codigo = await Roteador.Executar(
            ["specs", "diferencas", "--base", specs.Trava, "--novo", specs.Trava], saida, HandlerFalso.ComStatus(HttpStatusCode.NotFound));

        Assert.Equal(1, codigo);
        Assert.Contains("não encontrado em dono/specs", saida.ToString(), StringComparison.Ordinal);
    }
}
