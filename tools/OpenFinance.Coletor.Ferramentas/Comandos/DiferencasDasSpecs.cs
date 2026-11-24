using OpenFinance.Coletor.Catalogo.Dominio;
using OpenFinance.Coletor.Catalogo.Travamento;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary><c>specs diferencas</c>: operações novas, alteradas e removidas entre dois travamentos (FR-006, UC11).</summary>
internal static class DiferencasDasSpecs
{
    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida, HttpMessageHandler? handler = null)
    {
        var caminhoBase = opcoes.Valor("base");
        var caminhoNovo = opcoes.Valor("novo");
        if (caminhoBase is null || caminhoNovo is null)
        {
            await saida.WriteLineAsync("FALHA informe --base <lock> e --novo <lock>.").ConfigureAwait(false);
            return 1;
        }

        var token = opcoes.Valor("token") ?? Environment.GetEnvironmentVariable("SPECS_TOKEN");
        var anterior = await Preparar(caminhoBase, token, saida, handler).ConfigureAwait(false);
        var novo = await Preparar(caminhoNovo, token, saida, handler).ConfigureAwait(false);
        if (anterior is null || novo is null)
        {
            return 1;
        }

        var markdown = ComparadorDeVersoes.Comparar(anterior, novo).ParaMarkdown();
        await saida.WriteLineAsync(markdown).ConfigureAwait(false);
        if (opcoes.Valor("resumo") is { } resumo)
        {
            await File.AppendAllTextAsync(resumo, markdown).ConfigureAwait(false);
        }

        return 0;
    }

    /// <summary>Garante as specs do travamento baixadas e conferidas, e gera o catálogo em memória.</summary>
    private static async Task<CatalogoCompacto?> Preparar(string caminhoDaTrava, string? token, TextWriter saida, HttpMessageHandler? handler)
    {
        var trava = TravaDasSpecs.Ler(caminhoDaTrava);
        var pasta = BaixarSpecs.PastaPadrao(caminhoDaTrava, trava.Commit);
        if (VerificarSpecs.Conferir(trava, pasta).Count > 0)
        {
            var erro = await BaixarSpecs.Baixar(trava, pasta, token, handler).ConfigureAwait(false);
            var falhas = erro is null ? VerificarSpecs.Conferir(trava, pasta).Select(f => f.ToString()).ToList() : [erro];
            if (falhas.Count > 0)
            {
                foreach (var falha in falhas)
                {
                    await saida.WriteLineAsync($"FALHA {falha}").ConfigureAwait(false);
                }

                return null;
            }
        }

        return GerarCatalogo.Gerar(trava, pasta);
    }
}
