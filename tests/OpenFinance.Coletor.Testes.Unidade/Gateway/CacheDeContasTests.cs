using System.Text;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Captura.Gateway;
using OpenFinance.Coletor.Testes.Unidade.Pseudonimo;

namespace OpenFinance.Coletor.Testes.Unidade.Gateway;

/// <summary>T038: o cache de contas aprendido das respostas (research R8).</summary>
public sealed class CacheDeContasTests
{
    private const string HashDaConta1 = "dc5b4aa08b2faa5aa3f0d6b20a276db64723a73e19c96a64761055acb557a766";
    private static readonly Guid Banco = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly Guid OutroBanco = new("dddddddd-4444-4444-8444-444444444444");

    private const string Lista = """
        {"data":[
          {"accountId":"acc-1","compeCode":"001","branchCode":"6272","number":"0094088392","checkDigit":"4"},
          {"accountId":"acc-x","compeCode":"001","number":"12a","checkDigit":"4"},
          {"compeCode":"001","number":"1","checkDigit":"4"},
          "lixo"
        ]}
        """;

    private static (CacheDeContas Cache, FakeTimeProvider Relogio) Novo(int teto = CacheDeContas.TetoPadrao)
    {
        var relogio = new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero));
        return (new CacheDeContas(PseudonimizadorTests.Criar(("local-1", "ativa", PseudonimizadorTests.ChaveFalsa)), relogio, teto), relogio);
    }

    private static byte[] Bytes(string texto) => Encoding.UTF8.GetBytes(texto);

    [Fact]
    public void Aprende_da_lista_e_do_detalhe_da_conta()
    {
        var (cache, _) = Novo();
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts", 200, Bytes(Lista));
        Assert.Equal(HashDaConta1, cache.Buscar(Banco, "acc-1"));
        Assert.Null(cache.Buscar(Banco, "acc-x"));
        Assert.Null(cache.Buscar(OutroBanco, "acc-1"));
        Assert.Equal(1, cache.Quantidade);

        cache.Aprender(Banco, "get", "/open-banking/accounts/v2/accounts/acc%202", 200, Bytes("""{"data":{"compeCode":"341","number":"12345678","checkDigit":"x"}}"""));
        Assert.Equal("6ae0a8b7daf45c7fb24025aad5c95cf95aaf3df2bc776764ce88dbeb7ab150e2", cache.Buscar(Banco, "acc 2"));
    }

    [Theory]
    [InlineData("POST", "/open-banking/accounts/v2/accounts", 200)]
    [InlineData("GET", "/open-banking/accounts/v2/accounts", 404)]
    [InlineData("GET", "/open-banking/accounts/v2/accounts", null)]
    [InlineData("GET", "/open-banking/credit-cards-accounts/v2/accounts", 200)]
    [InlineData("GET", "/open-banking/accounts/v2/balances", 200)]
    [InlineData("GET", "/open-banking/accounts/2/accounts", 200)]
    [InlineData("GET", "/open-banking/accounts/v/accounts", 200)]
    [InlineData("GET", "/open-banking/accounts/v2/accounts/acc-1/transactions", 200)]
    [InlineData("GET", "/outra/accounts/v2/accounts", 200)]
    public void Ignora_rota_metodo_ou_status_que_nao_servem(string metodo, string rota, int? status)
    {
        var (cache, _) = Novo();
        cache.Aprender(Banco, metodo, rota, status, Bytes(Lista));
        Assert.Equal(0, cache.Quantidade);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nao e json")]
    [InlineData("""{"meta":{}}""")]
    [InlineData("""{"data":{"accountId":"acc-1"}}""")]
    public void Corpo_vazio_invalido_ou_no_formato_errado_nao_ensina_nada(string corpo)
    {
        var (cache, _) = Novo();
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts", 200, Bytes(corpo));
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts/acc-1", 200, Bytes("""{"data":[]}"""));
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts/", 200, Bytes("""{"data":{"compeCode":"001","number":"1","checkDigit":"1"}}"""));
        Assert.Equal(0, cache.Quantidade);
    }

    [Fact]
    public void Expira_em_24_horas()
    {
        var (cache, relogio) = Novo();
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts", 200, Bytes(Lista));
        relogio.Advance(TimeSpan.FromHours(23));
        Assert.NotNull(cache.Buscar(Banco, "acc-1"));
        relogio.Advance(TimeSpan.FromHours(1));
        Assert.Null(cache.Buscar(Banco, "acc-1"));
        Assert.Equal(0, cache.Quantidade);
    }

    [Fact]
    public void Respeita_o_teto_e_libera_espaco_das_expiradas()
    {
        var (cache, relogio) = Novo(teto: 1);
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts/a", 200, Bytes("""{"data":{"compeCode":"001","number":"1","checkDigit":"1"}}"""));
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts/b", 200, Bytes("""{"data":{"compeCode":"001","number":"2","checkDigit":"1"}}"""));
        Assert.NotNull(cache.Buscar(Banco, "a"));
        Assert.Null(cache.Buscar(Banco, "b"));

        relogio.Advance(TimeSpan.FromHours(25));
        cache.Aprender(Banco, "GET", "/open-banking/accounts/v2/accounts/b", 200, Bytes("""{"data":{"compeCode":"001","number":"2","checkDigit":"1"}}"""));
        Assert.NotNull(cache.Buscar(Banco, "b"));
        Assert.Equal(1, cache.Quantidade);
    }
}
