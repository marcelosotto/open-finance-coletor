using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Catalogo;

/// <summary>RN91, FR-011 a FR-014, SC-002.</summary>
public class TabelaOficialTests
{
    private static readonly ICatalogo Embutido = CatalogoEmbutido.Carregar();

    [Fact]
    public void Cada_endpoint_tem_os_valores_da_F02()
    {
        var f02 = LeitorDeRecursos.LerTabela(File.ReadAllText(
            Repositorio.Caminho("tests", "OpenFinance.Coletor.Testes.Unidade", "Catalogo", "dados", "f02-30-10-2026.json")));

        var divergencias = Divergencias(Embutido, f02).ToList();

        Assert.True(divergencias.Count == 0, string.Join("\n", divergencias));
        Assert.Equal(TimeSpan.FromSeconds(15), Embutido.TimeoutComum);
    }

    [Fact]
    public void Um_valor_diferente_e_apontado_com_endpoint_e_campo()
    {
        var f02 = LeitorDeRecursos.LerTabela(File.ReadAllText(Repositorio.Caminho("config", "tabela-de-endpoints.json")));
        var alterada = f02 with
        {
            Endpoints = [.. f02.Endpoints.Select(e => e is { Contrato: "accounts", Caminho: "/accounts" } ? e with { SlaMs = 9999 } : e)],
        };

        var divergencia = Assert.Single(Divergencias(Embutido, alterada));
        Assert.Equal("GET accounts/accounts: campo slaMs é 4000, a F02 diz 9999", divergencia);
    }

    [Fact]
    public void Linha_sem_operacao_e_operacao_sem_linha_quebram_a_carga()
    {
        Assert.True(Embutido.Pronto, string.Join("; ", Embutido.Problemas));
        var sobra = Fabrica.Catalogo((Fabrica.Op("accounts", "GET", "/accounts"), "Contas"));
        Assert.True(sobra.Pronto);
    }

    [Theory]
    [InlineData("1000", typeof(Tpm.Fixo))]
    [InlineData("null", typeof(Tpm.NaoDefinido))]
    [InlineData("\"faixa-qca\"", typeof(Tpm.FaixaQca))]
    public void O_tpm_vira_o_tipo_certo(string valor, Type tipo)
    {
        var tabela = LeitorDeRecursos.LerTabela(Linha($"\"tpm\": {valor}"));

        Assert.IsType(tipo, tabela.Endpoints[0].Tpm);
        Assert.Equal(tipo == typeof(Tpm.FaixaQca), tabela.Endpoints[0].Tpm.DependeDosConsentimentosAtivos);
    }

    [Fact]
    public void Endpoint_faixa_qca_do_catalogo_depende_dos_consentimentos()
    {
        var faixa = Embutido.Operacoes.Select(Embutido.ClasseDe).Where(c => c?.Tpm is Tpm.FaixaQca).ToList();

        Assert.NotEmpty(faixa);
        Assert.All(faixa, c => Assert.True(c!.Tpm.DependeDosConsentimentosAtivos));
    }

    [Theory]
    [InlineData("\"tpm\": \"outro\"", "tpm inválido")]
    [InlineData("\"tpm\": 0", "tpm inválido")]
    [InlineData("\"sem\": 1", "campo obrigatório ausente: tpm")]
    [InlineData("\"tpm\": 1, \"frequencia\": \"rapida\"", "frequência inválida")]
    [InlineData("\"tpm\": 1, \"metodo\": \"TRACE\"", "método inválido")]
    [InlineData("\"tpm\": 1, \"slaMs\": \"x\"", "campo inteiro ausente: slaMs")]
    public void Valor_de_outro_tipo_falha_a_carga(string trecho, string mensagem)
    {
        var erro = Assert.Throws<RecursoInvalidoException>(() => LeitorDeRecursos.LerTabela(Linha(trecho)));
        Assert.Contains(mensagem, erro.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]", "a raiz precisa ser um objeto")]
    [InlineData("""{"fonte":"x","timeoutSegundos":15,"tps":300,"excluidas":[]}""", "lista obrigatória ausente: endpoints")]
    public void Tabela_malformada_falha(string json, string mensagem)
    {
        var erro = Assert.Throws<RecursoInvalidoException>(() => LeitorDeRecursos.LerTabela(json));
        Assert.Contains(mensagem, erro.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"formato":2,"repositorio":"a","commit":"b","operacoes":[]}""", "formato diferente de 1")]
    [InlineData("""{"formato":1,"repositorio":"a","commit":"b","operacoes":[{"api":"x"}]}""", "campo obrigatório ausente: versao")]
    public void Catalogo_malformado_falha(string json, string mensagem)
    {
        var erro = Assert.Throws<RecursoInvalidoException>(() => LeitorDeRecursos.LerCatalogo(json));
        Assert.Contains(mensagem, erro.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("specs.lock.json", "specs-lock.schema.json")]
    [InlineData("src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json", "catalogo.schema.json")]
    [InlineData("config/tabela-de-endpoints.json", "tabela-de-endpoints.schema.json")]
    public void Os_arquivos_passam_no_esquema(string arquivo, string esquema)
    {
        var schema = JsonSchema.FromText(File.ReadAllText(Repositorio.Caminho("specs", "001-fundacao-e-catalogo", "contracts", esquema)));
        var resultado = schema.Evaluate(JsonDocument.Parse(File.ReadAllText(Repositorio.Caminho(arquivo.Split('/')))).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });

        Assert.True(resultado.IsValid, string.Join("\n", (resultado.Details ?? []).Where(d => d.Errors is { Count: > 0 }).Select(d => $"{d.InstanceLocation}: {string.Join(", ", d.Errors!.Values)}")));
    }

    [Fact]
    public void A_chave_contrato_metodo_caminho_e_unica()
    {
        var tabela = LeitorDeRecursos.LerTabela(File.ReadAllText(Repositorio.Caminho("config", "tabela-de-endpoints.json")));

        var repetidas = tabela.Endpoints.GroupBy(e => (e.Contrato, e.Metodo, e.Caminho)).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Empty(repetidas);
    }

    /// <summary>Compara a classe embutida de cada operação com a F02 esperada.</summary>
    internal static IEnumerable<string> Divergencias(ICatalogo catalogo, TabelaDeEndpoints f02)
    {
        var esperadas = f02.Endpoints.ToDictionary(e => (e.Contrato, e.Metodo, e.Caminho));
        foreach (var operacao in catalogo.Operacoes)
        {
            var atual = catalogo.ClasseDe(operacao);
            var nome = $"{operacao.Metodo} {operacao.Api}{operacao.Caminho}";
            if (atual is null || !esperadas.TryGetValue((operacao.Api, operacao.Metodo, operacao.Caminho), out var esperada))
            {
                yield return $"{nome}: sem linha";
                continue;
            }

            foreach (var (campo, valor, f02Valor) in new (string, object?, object?)[]
                     {
                         ("frequencia", atual.Frequencia, esperada.Frequencia),
                         ("tpm", atual.Tpm, esperada.Tpm),
                         ("limiteMensal", atual.LimiteMensal, esperada.LimiteMensal),
                         ("slaMs", atual.SlaMs, esperada.SlaMs),
                     })
            {
                if (!Equals(valor, f02Valor))
                {
                    yield return $"{nome}: campo {campo} é {valor}, a F02 diz {f02Valor}";
                }
            }
        }
    }

    private static string Linha(string trecho)
    {
        var campos = new Dictionary<string, string>
        {
            ["contrato"] = "\"accounts\"",
            ["secao"] = "\"Contas\"",
            ["metodo"] = "\"GET\"",
            ["caminho"] = "\"/accounts\"",
            ["frequencia"] = "\"alta\"",
            ["slaMs"] = "1500",
            ["limiteMensal"] = "null",
        };
        var extras = JsonNode.Parse("{" + trecho + "}")!.AsObject();
        foreach (var (chave, valor) in extras)
        {
            campos[chave] = valor?.ToJsonString() ?? "null";
        }

        var linha = "{" + string.Join(",", campos.Select(c => $"\"{c.Key}\":{c.Value}")) + "}";
        return $$"""{"fonte":"x","timeoutSegundos":15,"tps":300,"endpoints":[{{linha}}],"excluidas":[]}""";
    }
}
