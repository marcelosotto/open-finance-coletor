using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Leitura;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Passos dos cenários RN91 de catalogo.feature.</summary>
[Binding]
public sealed class TabelaOficialPassos
{
    private ICatalogo? _catalogo;
    private ClasseDoEndpoint? _classe;
    private CatalogoCarregado? _comFalta;
    private OperacaoCompacta? _semLinha;

    [Given("o catálogo carregado")]
    public void DadoOCatalogoCarregado() => _catalogo = CatalogoEmbutido.Carregar();

    [Then("classe, TPM, limite operacional e SLA de cada endpoint devem ser iguais aos da tabela oficial")]
    public void EntaoIguaisATabela()
    {
        var f02 = LeitorDeRecursos.LerTabela(File.ReadAllText(
            Repositorio.Caminho("tests", "OpenFinance.Coletor.Testes.Unidade", "Catalogo", "dados", "f02-30-10-2026.json")));
        var esperadas = f02.Endpoints.ToDictionary(e => (e.Contrato, e.Metodo, e.Caminho));
        Assert.True(_catalogo!.Pronto);
        Assert.All(_catalogo.Operacoes, operacao =>
        {
            var atual = _catalogo.ClasseDe(operacao)!;
            var esperada = esperadas[(operacao.Api, operacao.Metodo, operacao.Caminho)];
            Assert.Equal(
                (esperada.Frequencia, esperada.Tpm, esperada.LimiteMensal, esperada.SlaMs),
                (atual.Frequencia, atual.Tpm, atual.LimiteMensal, atual.SlaMs));
        });
    }

    [Then("o timeout comum deve ser de {int} segundos")]
    public void EntaoOTimeout(int segundos) => Assert.Equal(TimeSpan.FromSeconds(segundos), _catalogo!.TimeoutComum);

    [Given("uma operação do catálogo sem linha na tabela oficial e fora da lista de exclusões")]
    public void DadoOperacaoSemLinha()
    {
        _semLinha = new OperacaoCompacta("accounts", "2.5.1", "v2", "GET", "/open-banking/accounts/v2", "/accounts/{accountId}/nova");
        _comFalta = null;
    }

    [When("o CI roda")]
    public void QuandoOCiRoda() =>
        _comFalta = CatalogoCarregado.Criar(new CatalogoCompacto("dono/specs", new string('0', 40), [_semLinha!]), new TabelaDeEndpoints("x", 15, 300, [], []));

    [Then("o build deve falhar nomeando a operação")]
    public void EntaoFalhaNomeandoAOperacao()
    {
        Assert.False(_comFalta!.Pronto);
        Assert.Contains("operação sem linha na tabela oficial: GET accounts/accounts/{accountId}/nova", _comFalta.Problemas);
    }

    [Given("um endpoint com TPM {string} na tabela oficial")]
    public void DadoUmEndpointComTpm(string tpm)
    {
        Assert.Equal("Faixa QCA", tpm);
        _catalogo = CatalogoEmbutido.Carregar();
    }

    [When("o catálogo é consultado")]
    public void QuandoConsultado() =>
        _classe = _catalogo!.Operacoes.Select(_catalogo.ClasseDe).First(c => c?.Tpm is Tpm.FaixaQca);

    [Then("o endpoint deve vir marcado como dependente dos consentimentos ativos")]
    public void EntaoDependeDosConsentimentos() => Assert.True(_classe!.Tpm.DependeDosConsentimentosAtivos);
}
