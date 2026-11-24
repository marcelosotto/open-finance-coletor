using System.Net;
using OpenFinance.Coletor.Ferramentas;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Ferramentas;

public class BaixarEVerificarSpecsTests
{
    [Fact]
    public async Task Baixar_grava_so_o_catalogo_e_as_specs_travadas()
    {
        using var specs = new SpecsDeTeste();
        var arquivos = specs.Specs.ToDictionary(s => $"contracts/expansion/snapshots/{s.Key}.yaml", s => s.Value);
        arquivos[SpecsDeTeste.CaminhoDoCatalogo] = CatalogoDoCommit(specs);
        arquivos["README.md"] = "fora do travamento";
        Directory.Delete(specs.PastaDasSpecs, recursive: true);
        var handler = new HandlerFalso(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(TarGz.Montar(arquivos)) });
        var saida = new StringWriter();

        var codigo = await Roteador.Executar(["specs", "baixar", "--lock", specs.Trava], saida, handler);

        Assert.Equal(0, codigo);
        Assert.Contains("2 contratos de", saida.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(specs.PastaDasSpecs, "README.md")));
        Assert.Equal(
            new Uri($"https://codeload.github.com/dono/specs/tar.gz/{SpecsDeTeste.Commit}"),
            handler.Pedidos.Single().RequestUri);
        Assert.Equal(0, await Roteador.Executar(["specs", "verificar", "--lock", specs.Trava], new StringWriter()));
    }

    [Fact]
    public async Task Commit_inexistente_falha_nomeando_o_commit()
    {
        using var specs = new SpecsDeTeste();
        var saida = new StringWriter();

        var codigo = await Roteador.Executar(["specs", "baixar", "--lock", specs.Trava], saida, HandlerFalso.ComStatus(HttpStatusCode.NotFound));

        Assert.Equal(1, codigo);
        Assert.Contains($"commit {SpecsDeTeste.Commit} não encontrado em dono/specs", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Outro_erro_http_falha_com_o_status()
    {
        using var specs = new SpecsDeTeste();
        var saida = new StringWriter();

        var codigo = await Roteador.Executar(["specs", "baixar", "--lock", specs.Trava], saida, HandlerFalso.ComStatus(HttpStatusCode.BadGateway));

        Assert.Equal(1, codigo);
        Assert.Contains("HTTP 502", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_token_vira_bearer_so_quando_existe()
    {
        using var specs = new SpecsDeTeste();
        var comToken = HandlerFalso.ComStatus(HttpStatusCode.NotFound);
        var semToken = HandlerFalso.ComStatus(HttpStatusCode.NotFound);

        await Roteador.Executar(["specs", "baixar", "--lock", specs.Trava, "--token", "abc"], new StringWriter(), comToken);
        await Roteador.Executar(["specs", "baixar", "--lock", specs.Trava, "--token", ""], new StringWriter(), semToken);

        Assert.Equal("Bearer abc", comToken.Pedidos.Single().Headers.Authorization?.ToString());
        Assert.Null(semToken.Pedidos.Single().Headers.Authorization);
    }

    [Fact]
    public async Task Travamento_ausente_falha_antes_de_baixar()
    {
        var saida = new StringWriter();
        var handler = HandlerFalso.ComStatus(HttpStatusCode.OK);

        var codigo = await Roteador.Executar(["specs", "baixar", "--lock", "nao-existe.lock.json"], saida, handler);

        Assert.Equal(1, codigo);
        Assert.Contains("FALHA Arquivo de trava não encontrado", saida.ToString(), StringComparison.Ordinal);
        Assert.Empty(handler.Pedidos);
    }

    [Fact]
    public async Task Pasta_integra_e_conferida()
    {
        using var specs = new SpecsDeTeste();
        var saida = new StringWriter();

        Assert.Equal(0, await Roteador.Executar(["specs", "verificar", "--lock", specs.Trava], saida));
        Assert.Contains("2 contratos conferidos", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hash_divergente_falha_com_os_dois_hashes()
    {
        using var specs = new SpecsDeTeste();
        var arquivo = Path.Combine(specs.PastaDasSpecs, "contracts/expansion/snapshots/accounts.yaml");
        await File.AppendAllTextAsync(arquivo, "# adulterado\n");
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["specs", "verificar", "--lock", specs.Trava], saida));
        Assert.Contains("contracts/expansion/snapshots/accounts.yaml: SHA-256 divergente: esperado", saida.ToString(), StringComparison.Ordinal);
        Assert.Contains("encontrado", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Arquivo_faltando_e_sobrando_falham_nomeando_o_arquivo()
    {
        using var specs = new SpecsDeTeste();
        File.Delete(Path.Combine(specs.PastaDasSpecs, "contracts/expansion/snapshots/loans.yaml"));
        await File.WriteAllTextAsync(Path.Combine(specs.PastaDasSpecs, "contracts/extra.yaml"), "x");
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["specs", "verificar", "--lock", specs.Trava], saida));
        Assert.Contains("contracts/expansion/snapshots/loans.yaml: arquivo não encontrado", saida.ToString(), StringComparison.Ordinal);
        Assert.Contains("contracts/extra.yaml: arquivo sem hash registrado", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comando_desconhecido_mostra_a_ajuda()
    {
        var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["qualquer"], saida));
        Assert.Contains("Uso:", saida.ToString(), StringComparison.Ordinal);
    }

    private static string CatalogoDoCommit(SpecsDeTeste specs) =>
        File.ReadAllText(Path.Combine(specs.PastaDasSpecs, SpecsDeTeste.CaminhoDoCatalogo));
}
