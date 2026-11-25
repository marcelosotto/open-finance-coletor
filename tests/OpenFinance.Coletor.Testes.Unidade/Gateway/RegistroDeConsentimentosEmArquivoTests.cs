using System.Collections;
using System.Reflection;
using System.Text.Json;
using Json.Schema;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Testes.Unidade.Comum;
using OpenFinance.Coletor.Testes.Unidade.Pseudonimo;

namespace OpenFinance.Coletor.Testes.Unidade.Gateway;

/// <summary>T013: o registro de consentimentos lido do arquivo de teste (research R6).</summary>
public sealed class RegistroDeConsentimentosEmArquivoTests
{
    private static readonly string Arquivo = Repositorio.Caminho("config", "consentimentos-de-teste.json");

    private static RegistroDeConsentimentosEmArquivo Registro() =>
        RegistroDeConsentimentosEmArquivo.DeArquivo(Arquivo, PseudonimizadorTests.Criar(("local-1", "ativa", PseudonimizadorTests.ChaveFalsa)));

    [Fact]
    public void O_arquivo_de_teste_passa_no_esquema()
    {
        var schema = JsonSchema.FromText(File.ReadAllText(Repositorio.Caminho("specs", "003-gateway-de-medicao", "contracts", "consentimentos-de-teste.schema.json")));
        var resultado = schema.Evaluate(JsonDocument.Parse(File.ReadAllText(Arquivo)).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        Assert.True(resultado.IsValid, string.Join("\n", (resultado.Details ?? []).Where(d => d.Errors is { Count: > 0 }).Select(d => $"{d.InstanceLocation}: {string.Join(", ", d.Errors!.Values)}")));
    }

    [Fact]
    public async Task Consentimento_conhecido_resolve_o_banco_e_o_cliente_pseudonimizados()
    {
        var registro = Registro();
        Assert.Equal(2, registro.Quantidade);
        var mariana = await registro.ResolverAsync("c-mariana-estavel", TestContext.Current.CancellationToken);
        Assert.NotNull(mariana);
        Assert.Equal(Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222"), mariana.ServerOrgId);
        Assert.Equal("https://api.bancoestavel.exemplo", mariana.EndpointUriPrefix);
        Assert.Equal("4d2c9a26e101c1c186613e4aae819c0b4465d81de493bbf6ad99877924a8e769", mariana.DocumentHash);
        Assert.Equal("local-1", mariana.HmacKeyVersion);
        Assert.Equal("dc5b4aa08b2faa5aa3f0d6b20a276db64723a73e19c96a64761055acb557a766", mariana.AccountHashPorConta["acc-1"]);
        Assert.Equal(2, mariana.AccountHashPorConta.Count);

        var aurora = await registro.ResolverAsync("c-aurora-alfa", TestContext.Current.CancellationToken);
        Assert.Equal("98b9287de84b549e4ea432ee4148b8670b0f7360cc32a3393a08e9776f0681cb", aurora!.DocumentHash);
        Assert.Equal("https://openbanking.bancoalfa.exemplo/api", aurora.EndpointUriPrefix);
        Assert.Single(aurora.AccountHashPorConta);
    }

    [Fact]
    public async Task Consentimento_desconhecido_devolve_vazio() =>
        Assert.Null(await Registro().ResolverAsync("c-que-nao-existe", TestContext.Current.CancellationToken));

    [Fact]
    public async Task Documento_invalido_e_conta_invalida_ficam_sem_pseudonimo()
    {
        const string json = """
            {"consentimentos":[{"consentId":"c-x","serverOrgId":"bbbbbbbb-2222-4222-8222-222222222222","endpointUriPrefix":"https://x.exemplo","documento":"123",
              "contas":[{"accountId":"a","compeCode":"1","number":"12a","checkDigit":"4"}]},
             {"consentId":"c-y","serverOrgId":"bbbbbbbb-2222-4222-8222-222222222222","endpointUriPrefix":"https://x.exemplo","documento":"90012345678"}]}
            """;
        var registro = RegistroDeConsentimentosEmArquivo.DeConteudo(json, PseudonimizadorTests.Criar(("local-1", "ativa", PseudonimizadorTests.ChaveFalsa)));
        var x = (await registro.ResolverAsync("c-x", TestContext.Current.CancellationToken))!;
        Assert.Null(x.DocumentHash);
        Assert.Null(x.HmacKeyVersion);
        Assert.Empty(x.AccountHashPorConta);
        Assert.Empty((await registro.ResolverAsync("c-y", TestContext.Current.CancellationToken))!.AccountHashPorConta);
        Assert.Throws<ArgumentNullException>(() => RegistroDeConsentimentosEmArquivo.DeConteudo(json, null!));
    }

    [Fact]
    public async Task Documento_e_numero_da_conta_em_claro_nao_ficam_no_objeto_carregado()
    {
        var registro = Registro();
        var proibidos = new[] { "900.123.456-78", "90012345678", "12.ABC.345/01DE-35", "12ABC34501DE35", "0094088392", "94088392", "0011223344", "12345678" };
        foreach (var id in new[] { "c-mariana-estavel", "c-aurora-alfa" })
        {
            var textos = new List<string>();
            Coletar(await registro.ResolverAsync(id, TestContext.Current.CancellationToken), textos, 0);
            Assert.NotEmpty(textos);
            foreach (var proibido in proibidos)
            {
                Assert.DoesNotContain(textos, t => t.Contains(proibido, StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public async Task O_cache_guarda_por_5_minutos_e_nao_guarda_o_desconhecido()
    {
        var relogio = new FakeTimeProvider(DateTimeOffset.Parse("2026-11-24T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var fonte = new FonteContada(Registro());
        var cache = new RegistroComCache(fonte, relogio);
        var ct = TestContext.Current.CancellationToken;

        Assert.NotNull(await cache.ResolverAsync("c-mariana-estavel", ct));
        relogio.Advance(TimeSpan.FromMinutes(4));
        Assert.NotNull(await cache.ResolverAsync("c-mariana-estavel", ct));
        Assert.Equal(1, fonte.Consultas);
        relogio.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(await cache.ResolverAsync("c-mariana-estavel", ct));
        Assert.Equal(2, fonte.Consultas);

        Assert.Null(await cache.ResolverAsync("c-nenhum", ct));
        Assert.Null(await cache.ResolverAsync("c-nenhum", ct));
        Assert.Equal(4, fonte.Consultas);
    }

    [Fact]
    public async Task A_troca_da_versao_ativa_pseudonimiza_de_novo_e_invalida_o_cache()
    {
        var versoes = new OpenFinance.Coletor.Pseudonimo.Dominio.VersoesRecarregaveis(
            OpenFinance.Coletor.Pseudonimo.Dominio.VersoesDaChave.De([("local-1", "ativa", PseudonimizadorTests.ChaveFalsa)]));
        var pseudonimizador = new OpenFinance.Coletor.Pseudonimo.Dominio.Pseudonimizador(versoes);
        var relogio = new FakeTimeProvider();
        var cache = new RegistroComCache(RegistroDeConsentimentosEmArquivo.DeArquivo(Arquivo, pseudonimizador), relogio, () => pseudonimizador.VersaoAtiva);
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal("local-1", (await cache.ResolverAsync("c-mariana-estavel", ct))!.HmacKeyVersion);

        versoes.Atualizar(OpenFinance.Coletor.Pseudonimo.Dominio.VersoesDaChave.De(
            [("local-2", "ativa", PseudonimizadorTests.OutraChaveFalsa), ("local-1", "so-busca", PseudonimizadorTests.ChaveFalsa)]));
        var depois = await cache.ResolverAsync("c-mariana-estavel", ct);
        Assert.Equal("local-2", depois!.HmacKeyVersion);
        Assert.NotEqual("4d2c9a26e101c1c186613e4aae819c0b4465d81de493bbf6ad99877924a8e769", depois.DocumentHash);
        Assert.Same(depois, await cache.ResolverAsync("c-mariana-estavel", ct));
    }

    private static void Coletar(object? valor, List<string> textos, int nivel)
    {
        if (valor is null || nivel > 5)
        {
            return;
        }

        switch (valor)
        {
            case string texto:
                textos.Add(texto);
                return;
            case Guid or ValueType:
                textos.Add(valor.ToString()!);
                return;
            case IDictionary dicionario:
                foreach (DictionaryEntry par in dicionario)
                {
                    Coletar(par.Key, textos, nivel + 1);
                    Coletar(par.Value, textos, nivel + 1);
                }

                return;
        }

        foreach (var campo in valor.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            Coletar(campo.GetValue(valor), textos, nivel + 1);
        }
    }

    private sealed class FonteContada(IRegistroDeConsentimentos fonte) : IRegistroDeConsentimentos
    {
        public int Consultas { get; private set; }

        public ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken)
        {
            Consultas++;
            return fonte.ResolverAsync(consentId, cancellationToken);
        }
    }
}
