using OpenFinance.Coletor.Catalogo.Travamento;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Catalogo;

public class TravaDasSpecsTests
{
    private const string Commit = "7bdb9c1a6c4c265d7aabcdbc662f94c61718135e";
    private const string Hash = "11aefe3b7a87e4ad8c0dcaf32b118a9b7f2b873bbbf171786ada6605809aa223";

    [Fact]
    public void O_travamento_do_repositorio_e_lido()
    {
        var trava = TravaDasSpecs.Ler(Repositorio.Caminho("specs.lock.json"));

        Assert.Equal("marcelosotto/open-finance-specs", trava.Repositorio);
        Assert.Equal(Commit, trava.Commit);
        Assert.Equal(15, trava.Contratos.Count);
    }

    [Fact]
    public void Arquivo_ausente_falha_nomeando_o_arquivo()
    {
        var erro = Assert.Throws<TravaInvalidaException>(() => TravaDasSpecs.Ler("nao-existe.lock.json"));
        Assert.Contains("nao-existe.lock.json", erro.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{", "JSON inválido")]
    [InlineData("""{"commit":"7bdb9c1a6c4c265d7aabcdbc662f94c61718135e","contratos":[]}""", "repositorio")]
    [InlineData("""{"repositorio":"x","commit":"7bdb9c1a6c4c265d7aabcdbc662f94c61718135e","contratos":[]}""", "repositorio inválido")]
    [InlineData("""{"repositorio":"a/b","commit":"ABC","contratos":[]}""", "commit inválido")]
    [InlineData("""{"repositorio":"a/b","commit":"7bdb9c1a6c4c265d7aabcdbc662f94c61718135e","contratos":[]}""", "pelo menos um contrato")]
    [InlineData("""{"repositorio":"a/b","commit":"7bdb9c1a6c4c265d7aabcdbc662f94c61718135e","contratos":[{"id":"x","caminhoLocal":"x.yml","sha256":"curto"}]}""", "sha256 inválido")]
    [InlineData("""{"repositorio":"a/b","commit":"7bdb9c1a6c4c265d7aabcdbc662f94c61718135e","contratos":[{"id":"","caminhoLocal":"x.yml","sha256":"11aefe3b7a87e4ad8c0dcaf32b118a9b7f2b873bbbf171786ada6605809aa223"}]}""", "sem id")]
    public void Travamento_malformado_falha_nomeando_o_problema(string json, string trecho)
    {
        var erro = Assert.Throws<TravaInvalidaException>(() => TravaDasSpecs.Interpretar(json));
        Assert.Contains(trecho, erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Contrato_repetido_falha()
    {
        var json = $$"""
            {"repositorio":"a/b","commit":"{{Commit}}","contratos":[
              {"id":"accounts","caminhoLocal":"a.yml","sha256":"{{Hash}}"},
              {"id":"accounts","caminhoLocal":"b.yml","sha256":"{{Hash}}"}]}
            """;

        var erro = Assert.Throws<TravaInvalidaException>(() => TravaDasSpecs.Interpretar(json));
        Assert.Contains("contrato repetido: accounts", erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_catalogo_usa_o_caminho_padrao()
    {
        var json = $$"""{"repositorio":"a/b","commit":"{{Commit}}","contratos":[{"id":"x","caminhoLocal":"x.yml","sha256":"{{Hash}}"}]}""";

        Assert.Equal(TravaDasSpecs.CatalogoPadrao, TravaDasSpecs.Interpretar(json).Catalogo);
    }
}
