using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Testes.Unidade.Pseudonimo;

/// <summary>
/// T009: o HMAC com a chave falsa <c>local-1</c>. Os vetores foram calculados fora do Coletor na primeira
/// implementação e nunca mudam: o BFF roda os mesmos.
/// </summary>
public sealed class PseudonimizadorTests
{
    /// <summary>Base64 de <c>coletor-chave-falsa-do-ambiente-local</c>. Falsa, só para testes e ambiente local.</summary>
    public const string ChaveFalsa = "Y29sZXRvci1jaGF2ZS1mYWxzYS1kby1hbWJpZW50ZS1sb2NhbA==";

    /// <summary>Base64 de <c>outra-chave-falsa-do-ambiente-local</c>.</summary>
    public const string OutraChaveFalsa = "b3V0cmEtY2hhdmUtZmFsc2EtZG8tYW1iaWVudGUtbG9jYWw=";

    private static readonly Pseudonimizador Local = Criar(("local-1", "ativa", ChaveFalsa));

    public static Pseudonimizador Criar(params (string Versao, string Estado, string Chave)[] versoes) =>
        new(VersoesDaChave.De(versoes));

    [Theory]
    [InlineData("900.123.456-78", "4d2c9a26e101c1c186613e4aae819c0b4465d81de493bbf6ad99877924a8e769")]
    [InlineData("90012345678", "4d2c9a26e101c1c186613e4aae819c0b4465d81de493bbf6ad99877924a8e769")]
    [InlineData("12.ABC.345/01DE-35", "98b9287de84b549e4ea432ee4148b8670b0f7360cc32a3393a08e9776f0681cb")]
    public void Documento_bate_com_o_vetor_fixo(string documento, string esperado) =>
        Assert.Equal(new OpenFinance.Coletor.Pseudonimo.Dominio.Pseudonimo(esperado, "local-1"), Local.Documento(documento));

    [Fact]
    public void Contas_batem_com_os_vetores_fixos()
    {
        Assert.Equal("dc5b4aa08b2faa5aa3f0d6b20a276db64723a73e19c96a64761055acb557a766", Local.Conta("001", "6272", "0094088392", "4")!.Hash);
        Assert.Equal("6ae0a8b7daf45c7fb24025aad5c95cf95aaf3df2bc776764ce88dbeb7ab150e2", Local.Conta("341", null, "12345678", "x")!.Hash);
    }

    [Fact]
    public void P1_formatacoes_diferentes_do_mesmo_documento_dao_o_mesmo_hash() =>
        Assert.Equal(Local.Documento("900.123.456-78"), Local.Documento(" 900 123 456 78"));

    [Fact]
    public void P2_conta_e_documento_com_os_mesmos_digitos_dao_hashes_diferentes() =>
        Assert.NotEqual(Local.Documento("90012345678")!.Hash, Local.Conta("001", null, "90012345678", "0")!.Hash);

    [Fact]
    public void P3_a_versao_nao_mostra_a_chave()
    {
        var versao = VersoesDaChave.De([("local-1", "ativa", ChaveFalsa)]).Ativa;
        var texto = versao.ToString();
        Assert.Contains("local-1", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(ChaveFalsa, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Byte", texto, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("123")]
    public void P4_documento_invalido_devolve_nulo(string? documento)
    {
        Assert.Null(Local.Documento(documento));
        Assert.Empty(Local.DocumentoEmTodasAsVersoes(documento));
    }

    [Fact]
    public void Conta_invalida_devolve_nulo() => Assert.Null(Local.Conta("001", "1", "12a", "4"));

    [Fact]
    public void Busca_traz_a_versao_ativa_e_as_so_busca()
    {
        var pseudonimizador = Criar(("local-2", "ativa", OutraChaveFalsa), ("local-1", "so-busca", ChaveFalsa));
        var todos = pseudonimizador.DocumentoEmTodasAsVersoes("900.123.456-78");
        Assert.Equal(["local-2", "local-1"], todos.Select(p => p.Versao));
        Assert.Equal("4d2c9a26e101c1c186613e4aae819c0b4465d81de493bbf6ad99877924a8e769", todos[1].Hash);
        Assert.NotEqual(todos[1].Hash, todos[0].Hash);
        Assert.Equal("local-2", pseudonimizador.Documento("90012345678")!.Versao);
    }

    [Fact]
    public void Versoes_recarregaveis_trocam_a_ativa_sem_recriar_o_pseudonimizador()
    {
        var versoes = new VersoesRecarregaveis(VersoesDaChave.De([("local-1", "ativa", ChaveFalsa)]));
        var pseudonimizador = new Pseudonimizador(versoes);
        Assert.Equal("local-1", pseudonimizador.Documento("90012345678")!.Versao);
        versoes.Atualizar(VersoesDaChave.De([("local-2", "ativa", OutraChaveFalsa), ("local-1", "so-busca", ChaveFalsa)]));
        Assert.Equal("local-2", pseudonimizador.Documento("90012345678")!.Versao);
        Assert.Equal(2, versoes.Validas.Count);
        Assert.Throws<ArgumentNullException>(() => versoes.Atualizar(null!));
    }

    public static TheoryData<string> ConfiguracoesInvalidas() =>
    [
        "vazia",
        "so-busca",
        "duas-ativas",
        "repetida",
        "sem-nome",
        "estado-desconhecido",
        "nao-base64",
        "curta",
        "nula",
    ];

    [Theory]
    [MemberData(nameof(ConfiguracoesInvalidas))]
    public void Configuracao_sem_exatamente_uma_ativa_ou_com_chave_ruim_e_recusada(string caso)
    {
        (string, string, string)[] versoes = caso switch
        {
            "vazia" => [],
            "so-busca" => [("local-1", "so-busca", ChaveFalsa)],
            "duas-ativas" => [("local-1", "ativa", ChaveFalsa), ("local-2", "ativa", OutraChaveFalsa)],
            "repetida" => [("local-1", "ativa", ChaveFalsa), ("local-1", "so-busca", OutraChaveFalsa)],
            "sem-nome" => [(" ", "ativa", ChaveFalsa)],
            "estado-desconhecido" => [("local-1", "ligada", ChaveFalsa)],
            "nao-base64" => [("local-1", "ativa", "nao e base64!")],
            "curta" => [("local-1", "ativa", "Y3VydGE=")],
            _ => [("local-1", "ativa", null!)],
        };
        var erro = Assert.Throws<ArgumentException>(() => VersoesDaChave.De(versoes));
        Assert.DoesNotContain(ChaveFalsa, erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Entradas_nulas_sao_recusadas() => Assert.Throws<ArgumentNullException>(() => VersoesDaChave.De(null!));
}
