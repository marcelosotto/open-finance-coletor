using OpenFinance.Coletor.Catalogo.Travamento;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary><c>specs verificar</c>: confere o SHA-256 de cada spec travada (FR-002).</summary>
internal static class VerificarSpecs
{
    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        var caminhoDaTrava = opcoes.Valor("lock", "specs.lock.json");
        var trava = TravaDasSpecs.Ler(caminhoDaTrava);
        var pasta = opcoes.Valor("pasta") ?? BaixarSpecs.PastaPadrao(caminhoDaTrava, trava.Commit);

        var falhas = Conferir(trava, pasta);
        foreach (var falha in falhas)
        {
            await saida.WriteLineAsync($"FALHA {falha}").ConfigureAwait(false);
        }

        if (falhas.Count > 0)
        {
            return 1;
        }

        await saida.WriteLineAsync($"{trava.Contratos.Count} contratos conferidos no commit {trava.Commit}.").ConfigureAwait(false);
        return 0;
    }

    /// <summary>Confere a pasta das specs contra o travamento.</summary>
    public static IReadOnlyList<FalhaDeConferencia> Conferir(TravaDasSpecs trava, string pasta) =>
        ConferenciaDeHash.Conferir(
            trava,
            relativo =>
            {
                var arquivo = Path.Combine(pasta, relativo);
                return File.Exists(arquivo) ? File.ReadAllBytes(arquivo) : null;
            },
            () => Directory.Exists(pasta)
                ? Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories)
                    .Select(arquivo => Path.GetRelativePath(pasta, arquivo).Replace('\\', '/'))
                : []);
}
