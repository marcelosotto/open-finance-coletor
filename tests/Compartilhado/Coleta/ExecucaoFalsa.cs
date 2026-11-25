using System.Collections.Concurrent;
using OpenFinance.Coletor.Coleta.Agendamento;

namespace OpenFinance.Coletor.Testes.Compartilhado.Coleta;

/// <summary>
/// Uma execução de fluxo que só registra quem executou o quê, com atraso por transmissora (FR-021). Serve aos
/// testes do agendador; a execução real é da spec 005.
/// </summary>
internal sealed class ExecucaoFalsa : IExecucaoDeFluxo
{
    private readonly ConcurrentDictionary<string, TimeSpan> _atrasos = new(StringComparer.Ordinal);

    public ConcurrentQueue<(FluxoPego Fluxo, DateTimeOffset Inicio, DateTimeOffset Fim)> Execucoes { get; } = new();

    public void Atrasar(string transmissora, TimeSpan atraso) => _atrasos[transmissora] = atraso;

    public async Task<ResultadoDaExecucao> ExecutarAsync(FluxoPego fluxo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fluxo);
        var inicio = DateTimeOffset.UtcNow;
        if (_atrasos.TryGetValue(fluxo.Transmissora, out var atraso))
        {
            await Task.Delay(atraso, cancellationToken);
        }

        Execucoes.Enqueue((fluxo, inicio, DateTimeOffset.UtcNow));
        return new ResultadoDaExecucao("sucesso");
    }
}
