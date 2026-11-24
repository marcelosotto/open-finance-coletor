using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenFinance.Coletor.Catalogo;

namespace OpenFinance.Coletor.Testes.Unidade.Catalogo;

/// <summary>SC-004, G2 e a linha de base de desempenho da identificação.</summary>
public partial class TodasAsOperacoesTests(ITestOutputHelper saida)
{
    private static readonly ICatalogo Embutido = CatalogoEmbutido.Carregar();

    private static readonly string[] Desconhecidas =
    [
        "https://srv.exemplo/open-banking/accounts/v9/accounts",
        "https://srv.exemplo/open-banking/nao-existe/v1/x",
        "https://srv.exemplo/outra/coisa",
        "https://srv.exemplo/open-banking/accounts/v2/nada",
    ];

    /// <summary>Uma URL real para cada operação: valores nos parâmetros, prefixo de servidor e query string.</summary>
    public static IEnumerable<(OperacaoDoCatalogo Operacao, string Url)> Urls() =>
        Embutido.Operacoes.Select(o =>
            (o, "https://srv.exemplo/gw/x" + o.Prefixo + Parametro().Replace(o.Caminho, "valor-1") + "?page=2&page-size=25"));

    [Fact]
    public void Toda_operacao_resolve_para_o_proprio_template()
    {
        var erradas = Urls()
            .Select(u => (u.Operacao, Resultado: Embutido.Identificar(u.Operacao.Metodo, u.Url)))
            .Where(r => r.Resultado.UnknownEndpoint || r.Resultado.Endpoint != r.Operacao.Endpoint)
            .Select(r => $"{r.Operacao.Metodo} {r.Operacao.Endpoint} → '{r.Resultado.Endpoint}'")
            .ToList();

        Assert.Equal(75, Embutido.Operacoes.Count);
        Assert.Empty(erradas);
    }

    [Fact]
    public void Toda_url_fora_do_catalogo_sai_desconhecida()
    {
        Assert.All(Desconhecidas, url => Assert.True(Embutido.Identificar("GET", url).UnknownEndpoint, url));
    }

    [Fact]
    public void Varias_threads_tem_sempre_o_mesmo_resultado()
    {
        var urls = Urls().ToArray();
        var esperados = urls.Select(u => Embutido.Identificar(u.Operacao.Metodo, u.Url)).ToArray();

        Parallel.For(0, 8, _ =>
        {
            for (var i = 0; i < 10_000; i++)
            {
                var (operacao, url) = urls[i % urls.Length];
                Assert.Equal(esperados[i % urls.Length], Embutido.Identificar(operacao.Metodo, url));
            }
        });
    }

    [Fact]
    public void Linha_de_base_do_desempenho()
    {
        var urls = Urls().ToArray();
        var tempos = new double[20_000];
        for (var i = 0; i < tempos.Length; i++)
        {
            var (operacao, url) = urls[i % urls.Length];
            var inicio = Stopwatch.GetTimestamp();
            Embutido.Identificar(operacao.Metodo, url);
            tempos[i] = Stopwatch.GetElapsedTime(inicio).TotalMicroseconds;
        }

        Array.Sort(tempos);
        saida.WriteLine($"Identificar: mediana {tempos[tempos.Length / 2]:F1} µs, p99 {tempos[(int)(tempos.Length * 0.99)]:F1} µs (meta de RNF01 cobrada na spec 003).");
        Assert.True(tempos[^1] >= 0);
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parametro();
}
