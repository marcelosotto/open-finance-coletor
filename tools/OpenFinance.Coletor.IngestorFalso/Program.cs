namespace OpenFinance.Coletor.IngestorFalso;

/// <summary>
/// Ponto de entrada. Sem instruções de nível superior, para não gerar um segundo <c>Program</c> público
/// ao lado do Host nos projetos de teste.
/// </summary>
internal static class PontoDeEntrada
{
    public static async Task<int> Main(string[] args)
    {
        // "--verificar {url}" serve ao healthcheck do compose, porque a imagem não tem curl.
        if (args is ["--verificar", var url])
        {
            return await Verificacao.ExecutarAsync(new Uri(url)).ConfigureAwait(false);
        }

        await using var app = IngestorFalsoApp.Criar(OpcoesDoFalso.Ler(args));
        await app.RunAsync().ConfigureAwait(false);
        return 0;
    }
}
