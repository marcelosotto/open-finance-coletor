using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Catalogo.Dominio;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Passos dos cenários RN04 de catalogo.feature.</summary>
[Binding]
public sealed class IdentificacaoPassos(ContextoDoGateway gateway)
{
    private const string PrefixoDoTeste = "/open-banking/teste/v1";

    private ICatalogo _catalogo = CatalogoEmbutido.Carregar();
    private string _prefixo = string.Empty;
    private string? _metodo;
    private string? _url;
    private EndpointIdentificado? _resultado;
    private Exception? _erro;

    [Given("uma chamada {string} para {string}")]
    public void DadoUmaChamada(string metodo, string url)
    {
        _metodo = metodo;
        _url = url;
    }

    [Given("um catálogo com {string} e {string}")]
    public void DadoUmCatalogoCom(string primeiro, string segundo)
    {
        var operacoes = new[] { primeiro, segundo }
            .Select(c => new OperacaoCompacta("teste", "1.0.0", "v1", "GET", PrefixoDoTeste, c))
            .ToList();
        var tabela = new TabelaDeEndpoints("teste", 15, 300,
            [.. operacoes.Select(o => new ClasseDoEndpoint("teste", "Contas", "GET", o.Caminho, ClasseDeFrequencia.Alta, 1500, new Tpm.NaoDefinido(), null))],
            []);
        _catalogo = CatalogoCarregado.Criar(new CatalogoCompacto("dono/specs", new string('0', 40), operacoes), tabela);
        _prefixo = PrefixoDoTeste;
    }

    [When("o Coletor identifica o endpoint")]
    public async Task QuandoIdentifica()
    {
        if (gateway.ChamadaPendente is not null)
        {
            // captura-de-trafego.feature (RN04): a identificação acontece na medição de uma chamada pelo gateway.
            await gateway.ExecutarPendenteAsync();
            return;
        }

        Identificar(_metodo, _url);
    }

    [When("o Coletor identifica {string}")]
    public void QuandoIdentificaOCaminho(string caminho) => Identificar("GET", _prefixo + caminho);

    [Then("o template deve ser {string}")]
    public void EntaoOTemplate(string template) => Assert.Equal(_prefixo + template, _resultado!.Endpoint);

    [Then("a versão deve ser {string}")]
    public void EntaoAVersao(string versao) => Assert.Equal(versao, _resultado!.ApiVersion);

    [Then("a família deve ser {string}")]
    public void EntaoAFamilia(string familia) => Assert.Equal(familia, _resultado!.Family);

    [Then("o endpoint deve ser vazio e {string} verdadeiro")]
    public void EntaoDesconhecido(string campo)
    {
        Assert.Equal("unknownEndpoint", campo);
        Assert.Equal(string.Empty, _resultado!.Endpoint);
        Assert.True(_resultado.UnknownEndpoint);
    }

    [Then("nenhum erro deve ser lançado")]
    public void EntaoSemErro() => Assert.Null(_erro);

    private void Identificar(string? metodo, string? url)
    {
        try
        {
            _resultado = _catalogo.Identificar(metodo, url);
        }
        catch (InvalidOperationException erro)
        {
            _erro = erro;
        }
    }
}
