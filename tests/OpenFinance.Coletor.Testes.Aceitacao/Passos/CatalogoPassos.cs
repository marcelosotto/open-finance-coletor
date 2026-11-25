extern alias ferramentas;
using ferramentas::OpenFinance.Coletor.Ferramentas;
using ferramentas::OpenFinance.Coletor.Ferramentas.Comandos;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Catalogo.Travamento;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Passos dos cenários RN90 e UC11 de catalogo.feature.</summary>
[Binding]
public sealed class CatalogoPassos : IDisposable
{
    private readonly string _pastaTemporaria = Path.Combine(Path.GetTempPath(), "coletor-aceitacao", Guid.NewGuid().ToString("N"));
    private TravaDasSpecs? _trava;
    private ICatalogo? _catalogo;
    private string _arquivoAdulterado = string.Empty;
    private int _codigo;
    private string _saida = string.Empty;
    private CatalogoCompacto? _base;
    private CatalogoCompacto? _novo;
    private DiferencaEntreVersoes? _diferenca;

    [Given("que o arquivo de travamento aponta para o commit {string}")]
    public void DadoOTravamento(string commit)
    {
        _trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));
        Assert.Equal(commit, _trava.Commit);
    }

    [Given("os hashes dos arquivos de spec conferem")]
    public void DadoHashesConferem()
    {
        var falhas = VerificarSpecs.Conferir(_trava!, PastaDasSpecs(_trava!));
        Assert.True(falhas.Count == 0, "rode 'specs baixar' antes: " + string.Join("; ", falhas));
    }

    [Given("que o processo não tem acesso à rede")]
    public static void DadoSemRede()
    {
        // O catálogo embutido não faz chamada de rede (G8): nada a preparar.
    }

    [When("o catálogo é carregado")]
    [When("o catálogo embutido é carregado")]
    public void QuandoCarregado() => _catalogo = CatalogoEmbutido.Carregar();

    [Then("toda operação das specs fixadas deve estar no catálogo, com API, família, grupo, versão, método e template")]
    public void EntaoTodaOperacao()
    {
        Assert.True(_catalogo!.Pronto, string.Join("; ", _catalogo.Problemas));
        var geradas = GerarCatalogo.Gerar(_trava!, PastaDasSpecs(_trava!)).Operacoes.Select(o => o.Chave.ToString()).Order(StringComparer.Ordinal);
        Assert.Equal(geradas, _catalogo.Operacoes.Select(o => $"{o.Metodo} {o.Api}{o.Caminho}").Order(StringComparer.Ordinal));
        Assert.All(_catalogo.Operacoes, o =>
        {
            Assert.NotEmpty(o.Api);
            Assert.NotEmpty(o.Familia);
            Assert.NotEmpty(o.Grupo);
            Assert.NotEmpty(o.Versao);
            Assert.NotEmpty(o.Metodo);
            Assert.StartsWith("/open-banking/", o.Endpoint, StringComparison.Ordinal);
        });
    }

    [Then("nenhuma rota pode ter sido escrita à mão")]
    public void EntaoNenhumaRotaAMao()
    {
        var versionado = File.ReadAllText(Repositorio.Caminho("src", "OpenFinance.Coletor.Catalogo", "Recursos", "catalogo.json"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(LeitorDeRecursos.EscreverCatalogo(GerarCatalogo.Gerar(_trava!, PastaDasSpecs(_trava!))), versionado);
    }

    [Then("ele deve trazer as mesmas operações do commit fixado")]
    public void EntaoMesmasOperacoes()
    {
        var trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));
        Assert.True(_catalogo!.Pronto);
        Assert.Equal(trava.Commit, _catalogo.Commit);
        Assert.Equal(trava.Contratos.Select(c => c.Id).Order(StringComparer.Ordinal), _catalogo.Operacoes.Select(o => o.Api).Distinct().Order(StringComparer.Ordinal));
    }

    [Given("que o arquivo {string} tem um SHA-256 diferente do registrado")]
    public void DadoArquivoAdulterado(string arquivo)
    {
        var trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));
        var origem = PastaDasSpecs(trava);
        foreach (var caminho in Directory.EnumerateFiles(origem, "*", SearchOption.AllDirectories))
        {
            var destino = Path.Combine(_pastaTemporaria, Path.GetRelativePath(origem, caminho));
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            File.Copy(caminho, destino);
        }

        File.AppendAllText(Path.Combine(_pastaTemporaria, arquivo), "\n# adulterado\n");
        _arquivoAdulterado = arquivo;
    }

    [When("o build confere as specs")]
    public async Task QuandoOBuildConfere()
    {
        var saida = new StringWriter();
        _codigo = await Roteador.Executar(
            ["specs", "verificar", "--lock", Repositorio.Caminho("specs.lock.json"), "--pasta", _pastaTemporaria], saida);
        _saida = saida.ToString();
    }

    [Then("o build deve falhar nomeando {string}")]
    public void EntaoOBuildFalhaNomeando(string arquivo)
    {
        Assert.Equal(1, _codigo);
        Assert.Equal(_arquivoAdulterado, arquivo);
        Assert.Contains($"FALHA {arquivo}: SHA-256 divergente", _saida, StringComparison.Ordinal);
    }

    [Given("um PR que troca o commit fixado e cujos hashes conferem")]
    public void DadoUmPrQueTrocaOCommit()
    {
        _base = new CatalogoCompacto("dono/specs", new string('1', 40),
        [
            new OperacaoCompacta("accounts", "2.4.0", "v2", "GET", "/open-banking/accounts/v2", "/accounts"),
            new OperacaoCompacta("loans", "2.6.0", "v2", "GET", "/open-banking/loans/v2", "/contracts"),
        ]);
        _novo = new CatalogoCompacto("dono/specs", new string('2', 40),
        [
            new OperacaoCompacta("accounts", "2.5.1", "v2", "GET", "/open-banking/accounts/v2", "/accounts"),
            new OperacaoCompacta("funds", "1.1.0", "v1", "GET", "/open-banking/funds/v1", "/investments"),
        ]);
    }

    [When("o CI compara os dois commits")]
    public void QuandoOCiCompara() => _diferenca = ComparadorDeVersoes.Comparar(_base!, _novo!);

    [Then("o relatório deve listar as operações novas, alteradas e removidas")]
    public void EntaoORelatorioLista()
    {
        var markdown = _diferenca!.ParaMarkdown();
        Assert.Contains("### Novas (1)", markdown, StringComparison.Ordinal);
        Assert.Contains("### Alteradas (1)", markdown, StringComparison.Ordinal);
        Assert.Contains("### Removidas (1)", markdown, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_pastaTemporaria))
        {
            Directory.Delete(_pastaTemporaria, recursive: true);
        }
    }

    private static string PastaDasSpecs(TravaDasSpecs trava) => BaixarSpecs.PastaPadrao(Repositorio.Caminho("specs.lock.json"), trava.Commit);
}
