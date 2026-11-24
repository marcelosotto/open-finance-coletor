namespace OpenFinance.Coletor.IngestorFalso;

/// <summary>Healthcheck do contêiner: 0 se <c>/saude</c> responde 200.</summary>
internal static class Verificacao
{
    public static async Task<int> ExecutarAsync(Uri url)
    {
        using var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            using var resposta = await cliente.GetAsync(url).ConfigureAwait(false);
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
}
