using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>Opções de <c>gateway carga</c>.</summary>
internal sealed record OpcoesDaCargaDoGateway
{
    public int ChamadasPorSegundo { get; init; } = 200;

    public TimeSpan Duracao { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>O endereço do gateway com o prefixo, como <c>http://localhost:8180/gateway</c>.</summary>
    public Uri Gateway { get; init; } = new("http://localhost:8180/gateway");

    /// <summary>O endereço do proxy com o prefixo, como <c>http://localhost:18192/proxy</c>.</summary>
    public Uri Proxy { get; init; } = new("http://localhost:18192/proxy");

    public string Consentimento { get; init; } = "c-mariana-estavel";

    public string Rota { get; init; } = "/open-banking/accounts/v2/accounts";
}

/// <summary>O resultado de uma carga do gateway, em milissegundos.</summary>
internal sealed record ResultadoDaCargaDoGateway(
    long Chamadas, long Erros, double P50Direto, double P99Direto, double P50PeloGateway, double P99PeloGateway)
{
    /// <summary>O atraso acrescentado pelo gateway no p99 (RNF01, SC-001).</summary>
    public double AcrescimoNoP99 => P99PeloGateway - P99Direto;
}

/// <summary>
/// <c>gateway carga</c> (research R10): a mesma chamada, no mesmo ritmo, direto no proxy e pelo gateway, para
/// medir o tempo acrescentado. As duas sequências se alternam, para pegar as mesmas condições da máquina.
/// </summary>
internal static class CargaDoGateway
{
    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        var carga = new OpcoesDaCargaDoGateway
        {
            ChamadasPorSegundo = int.Parse(opcoes.Valor("chamadas-por-segundo", "200"), CultureInfo.InvariantCulture),
            Duracao = TimeSpan.Parse(opcoes.Valor("duracao", "00:05:00"), CultureInfo.InvariantCulture),
            Gateway = new Uri(opcoes.Valor("gateway", "http://localhost:8180/gateway")),
            Proxy = new Uri(opcoes.Valor("proxy", "http://localhost:18192/proxy")),
            Consentimento = opcoes.Valor("consentimento", "c-mariana-estavel"),
        };
        using var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var resultado = await RodarAsync(carga, cliente, saida, CancellationToken.None).ConfigureAwait(false);
        return resultado.Erros == 0 && resultado.AcrescimoNoP99 <= 10 ? 0 : 1;
    }

    public static async Task<ResultadoDaCargaDoGateway> RodarAsync(OpcoesDaCargaDoGateway carga, HttpClient cliente, TextWriter saida, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(carga);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(saida);
        var direto = new ConcurrentBag<double>();
        var peloGateway = new ConcurrentBag<double>();
        long erros = 0;
        long chamadas = 0;
        var emVoo = new List<Task>();
        var inicio = Stopwatch.StartNew();
        using var batida = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (inicio.Elapsed < carga.Duracao && await batida.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            var esperadas = (long)(inicio.Elapsed.TotalSeconds * carga.ChamadasPorSegundo);
            while (chamadas < esperadas)
            {
                var pelo = chamadas % 2 == 1;
                var alvo = Url(pelo ? carga.Gateway : carga.Proxy, carga.Consentimento, carga.Rota);
                emVoo.Add(MedirAsync(cliente, alvo, pelo ? peloGateway : direto, () => Interlocked.Increment(ref erros), cancellationToken));
                chamadas++;
            }

            emVoo.RemoveAll(t => t.IsCompleted);
        }

        await Task.WhenAll(emVoo).ConfigureAwait(false);
        var resultado = new ResultadoDaCargaDoGateway(
            chamadas,
            erros,
            CargaDeEnvio.Percentil([.. direto], 0.5),
            CargaDeEnvio.Percentil([.. direto], 0.99),
            CargaDeEnvio.Percentil([.. peloGateway], 0.5),
            CargaDeEnvio.Percentil([.. peloGateway], 0.99));
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Chamadas: {resultado.Chamadas}; erros: {resultado.Erros}")).ConfigureAwait(false);
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Direto no proxy: p50 {resultado.P50Direto:F2} ms, p99 {resultado.P99Direto:F2} ms")).ConfigureAwait(false);
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Pelo gateway: p50 {resultado.P50PeloGateway:F2} ms, p99 {resultado.P99PeloGateway:F2} ms")).ConfigureAwait(false);
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Acréscimo no p99: {resultado.AcrescimoNoP99:F2} ms (meta: até 10 ms)")).ConfigureAwait(false);
        return resultado;
    }

    private static Uri Url(Uri base_, string consentimento, string rota) =>
        new(base_.ToString().TrimEnd('/') + "/" + Uri.EscapeDataString(consentimento) + rota);

    private static async Task MedirAsync(HttpClient cliente, Uri alvo, ConcurrentBag<double> tempos, Action erro, CancellationToken cancellationToken)
    {
        var antes = Stopwatch.GetTimestamp();
        try
        {
            using var resposta = await cliente.GetAsync(alvo, cancellationToken).ConfigureAwait(false);
            await resposta.Content.CopyToAsync(Stream.Null, cancellationToken).ConfigureAwait(false);
            if (!resposta.IsSuccessStatusCode)
            {
                erro();
                return;
            }

            tempos.Add(Stopwatch.GetElapsedTime(antes).TotalMilliseconds);
        }
        catch (HttpRequestException)
        {
            erro();
        }
    }
}
