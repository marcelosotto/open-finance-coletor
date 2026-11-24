using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Ferramentas;
using OpenFinance.Coletor.Ferramentas.Comandos;

namespace OpenFinance.Coletor.Testes.Unidade.Ferramentas;

public class GerarCatalogoTests
{
    [Fact]
    public async Task Cada_operacao_sai_com_os_campos_da_spec_e_ordenada()
    {
        using var specs = new SpecsDeTeste();
        var destino = Path.Combine(specs.Raiz, "saida", "catalogo.json");

        var codigo = await Roteador.Executar(["catalogo", "gerar", "--lock", specs.Trava, "--saida", destino], new StringWriter());

        Assert.Equal(0, codigo);
        var texto = await File.ReadAllTextAsync(destino);
        Assert.DoesNotContain("\r", texto, StringComparison.Ordinal);
        Assert.NotEqual(0xEF, (await File.ReadAllBytesAsync(destino))[0]);
        var catalogo = LeitorDeRecursos.LerCatalogo(texto);
        Assert.Equal(SpecsDeTeste.Commit, catalogo.Commit);
        Assert.Equal("dono/specs", catalogo.Repositorio);
        Assert.Equal(
            ["accounts GET /accounts", "accounts GET /accounts/{accountId}", "loans GET /contracts", "loans GET /contracts/{contractId}"],
            catalogo.Operacoes.Select(o => $"{o.Api} {o.Metodo} {o.Caminho}"));
        var primeira = catalogo.Operacoes[0];
        Assert.Equal(("2.5.1", "v2", "/open-banking/accounts/v2"), (primeira.Versao, primeira.VersaoNaUrl, primeira.Prefixo));
    }

    [Fact]
    public async Task Conferir_passa_com_o_catalogo_gerado_e_falha_com_o_desatualizado()
    {
        using var specs = new SpecsDeTeste();
        var destino = Path.Combine(specs.Raiz, "catalogo.json");
        await Roteador.Executar(["catalogo", "gerar", "--lock", specs.Trava, "--saida", destino], new StringWriter());

        Assert.Equal(0, await Roteador.Executar(["catalogo", "conferir", "--lock", specs.Trava, "--saida", destino], new StringWriter()));

        var texto = await File.ReadAllTextAsync(destino);
        await File.WriteAllTextAsync(destino, texto.Replace("\"/contracts/{contractId}\"", "\"/contracts/{outro}\"", StringComparison.Ordinal));
        var saida = new StringWriter();
        Assert.Equal(1, await Roteador.Executar(["catalogo", "conferir", "--lock", specs.Trava, "--saida", destino], saida));
        Assert.Contains("Catálogo desatualizado: rode 'catalogo gerar'", saida.ToString(), StringComparison.Ordinal);
        Assert.Contains("GET loans/contracts/{contractId}", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Conferir_sem_arquivo_falha()
    {
        using var specs = new SpecsDeTeste();

        Assert.Equal(1, await Roteador.Executar(
            ["catalogo", "conferir", "--lock", specs.Trava, "--saida", Path.Combine(specs.Raiz, "nao-existe.json")], new StringWriter()));
    }

    [Fact]
    public void Spec_sem_servers_falha_nomeando_a_spec()
    {
        var yaml = SpecsDeTeste.Yaml("x", "1.0.0", string.Empty, ("get", "/a"));

        var erro = Assert.Throws<SpecInvalidaException>(() => GerarCatalogo.LerOperacoes("x", "x.yaml", yaml).ToList());
        Assert.Contains("x.yaml: spec sem servers[0].url", erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Prefixo_fora_do_padrao_falha()
    {
        var yaml = SpecsDeTeste.Yaml("x", "1.0.0", "/api/x/v1", ("get", "/a"));

        var erro = Assert.Throws<SpecInvalidaException>(() => GerarCatalogo.LerOperacoes("x", "x.yaml", yaml).ToList());
        Assert.Contains("prefixo fora do padrão", erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Spec_travada_ausente_pede_para_baixar()
    {
        using var specs = new SpecsDeTeste();
        File.Delete(Path.Combine(specs.PastaDasSpecs, "contracts/expansion/snapshots/loans.yaml"));
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["catalogo", "gerar", "--lock", specs.Trava, "--saida", Path.Combine(specs.Raiz, "c.json")], saida));
        Assert.Contains("loans.yaml: arquivo não encontrado. Rode 'specs baixar'", saida.ToString(), StringComparison.Ordinal);
    }
}
