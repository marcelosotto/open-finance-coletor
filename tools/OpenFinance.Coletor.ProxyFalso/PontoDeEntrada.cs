namespace OpenFinance.Coletor.ProxyFalso;

/// <summary>Ponto de entrada, sem instruções de nível superior (para não gerar um <c>Program</c> público).</summary>
internal static class PontoDeEntrada
{
    public static async Task<int> Main(string[] args)
    {
        // "--verificar {url}" serve ao healthcheck do compose, porque a imagem não tem curl.
        if (args is ["--verificar", var url])
        {
            using var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            try
            {
                using var resposta = await cliente.GetAsync(new Uri(url)).ConfigureAwait(false);
                return resposta.IsSuccessStatusCode ? 0 : 1;
            }
            catch (HttpRequestException)
            {
                return 1;
            }
            catch (TaskCanceledException)
            {
                return 1;
            }
        }

        await using var app = ProxyFalsoApp.Criar(OpcoesDoProxyFalso.Ler(args));
        await app.RunAsync().ConfigureAwait(false);
        return 0;
    }
}
