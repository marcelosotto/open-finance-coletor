using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Agendamento;

/// <summary>
/// O laço de uma transmissora nesta instância (RN20 a RN22, research R7): claim das vagas livres, até o teto por
/// claim, execução com concorrência limitada e sem esperar o lote, renovação dos leases enquanto trabalha e gravação
/// do resultado com a cerca do número. Sem fluxo vencido, espera o intervalo curto. Uma transmissora lenta só ocupa o próprio laço. Antes de gravar, a
/// política de desfecho decide a contagem de falhas, o backoff, a quarentena e o bloqueio (spec 006, UC07).
/// </summary>
public sealed partial class LacoDaTransmissora(
    string transmissora,
    IRepositorioDeFluxos fluxos,
    IExecucaoDeFluxo execucao,
    RegrasDoAgendamento regras,
    IdentidadeDaInstancia instancia,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger log,
    Random? sorteio = null,
    ConfiguracaoViva? viva = null)
{
    private readonly Random _sorteio = sorteio ?? Random.Shared;

    /// <summary>O teto por claim em vigor: o da seção <c>coleta</c>, quando a releitura da spec 008 está ligada.</summary>
    private int Teto => viva?.Coleta.TetoPorClaim ?? regras.Teto;

    private TimeSpan Lease => viva is null ? regras.Lease : TimeSpan.FromSeconds(viva.Coleta.LeaseSegundos);

    public string Transmissora => transmissora;

    /// <summary>
    /// O laço contínuo: mantém até <see cref="RegrasDoAgendamento.Concorrencia"/> fluxos em execução e pega mais assim
    /// que uma vaga abre, sem esperar os outros terminarem. O claim pede só as vagas livres, até o teto por claim, para
    /// não segurar leases de fluxos que ainda não vão rodar (RN20, RN22). Sem vaga, espera a primeira que abrir; sem
    /// fluxo vencido, espera a vaga ou o intervalo curto, o que vier antes.
    /// </summary>
    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        var ativos = new ConcurrentDictionary<string, (FluxoPego Fluxo, CancellationTokenSource Posse)>(StringComparer.Ordinal);
        var execucoes = new List<Task>();
        using var fim = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var renovacao = RenovarAsync(ativos, fim.Token);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                execucoes.RemoveAll(e => e.IsCompleted);
                var pedidos = Math.Min(Teto, regras.Concorrencia - execucoes.Count);
                var pegos = 0;
                if (pedidos > 0)
                {
                    try
                    {
                        foreach (var fluxo in await PegarAsync(pedidos, cancellationToken).ConfigureAwait(false))
                        {
                            var posse = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                            ativos[fluxo.Id] = (fluxo, posse);
                            execucoes.Add(ExecutarAsync(fluxo, posse, ativos, null, cancellationToken));
                            pegos++;
                        }

                        metricas.Ciclo(transmissora);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
#pragma warning disable CA1031 // Uma falha do claim não derruba o laço: alerta e tenta depois da espera.
                    catch (Exception erro)
#pragma warning restore CA1031
                    {
                        CicloFalhou(log, transmissora, erro.GetType().Name, erro);
                    }
                }

                if (pedidos > 0 && pegos == pedidos)
                {
                    // Pode haver mais vencidos e ainda pode sobrar vaga: pede de novo na hora.
                    continue;
                }

                try
                {
                    await EsperarVagaAsync(execucoes, comEspera: pedidos > 0, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
        finally
        {
            // As execuções tratam o próprio cancelamento: o lease de quem não terminou vence e o fluxo volta à fila.
            await Task.WhenAll(execucoes).ConfigureAwait(false);
            await fim.CancelAsync().ConfigureAwait(false);
            await renovacao.ConfigureAwait(false);
        }
    }

    /// <summary>Um claim e a execução de todos os fluxos pegos, até o fim. Devolve quantos foram pegos.</summary>
    public async Task<int> CicloAsync(CancellationToken cancellationToken)
    {
        var pegos = await PegarAsync(Teto, cancellationToken).ConfigureAwait(false);
        if (pegos.Count == 0)
        {
            return 0;
        }

        var ativos = new ConcurrentDictionary<string, (FluxoPego Fluxo, CancellationTokenSource Posse)>(StringComparer.Ordinal);
        using var fim = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var renovacao = RenovarAsync(ativos, fim.Token);
        using var vagas = new SemaphoreSlim(regras.Concorrencia);
        try
        {
            var execucoes = new Task[pegos.Count];
            for (var i = 0; i < pegos.Count; i++)
            {
                var posse = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                ativos[pegos[i].Id] = (pegos[i], posse);
                execucoes[i] = ExecutarAsync(pegos[i], posse, ativos, vagas, cancellationToken);
            }

            await Task.WhenAll(execucoes).ConfigureAwait(false);
        }
        finally
        {
            await fim.CancelAsync().ConfigureAwait(false);
            await renovacao.ConfigureAwait(false);
        }

        return pegos.Count;
    }

    /// <summary>O claim de até <paramref name="teto"/> fluxos vencidos. A transmissora desligada fica fora (spec 008, research R3).</summary>
    private async Task<IReadOnlyList<FluxoPego>> PegarAsync(int teto, CancellationToken cancellationToken)
    {
        if (viva?.Desligada(transmissora) == true)
        {
            return [];
        }

        var agora = relogio.GetUtcNow();
        var pegos = await fluxos.PegarAsync(transmissora, teto, instancia.Nome, agora, agora + Lease, cancellationToken).ConfigureAwait(false);
        if (pegos.Count > 0)
        {
            metricas.Pegos(transmissora, pegos.Count);
        }

        return pegos;
    }

    /// <summary>
    /// Sem execução, espera o intervalo curto. Com as vagas cheias, espera a primeira execução terminar. Com vaga e sem
    /// vencido, espera a primeira execução ou o intervalo curto, o que vier antes.
    /// </summary>
    private async Task EsperarVagaAsync(List<Task> execucoes, bool comEspera, CancellationToken cancellationToken)
    {
        if (execucoes.Count == 0)
        {
            await Task.Delay(regras.Espera, relogio, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!comEspera)
        {
            await Task.WhenAny(execucoes).WaitAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        using var cedo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var espera = Task.Delay(regras.Espera, relogio, cedo.Token);
        await Task.WhenAny(Task.WhenAny(execucoes), espera).ConfigureAwait(false);
        await cedo.CancelAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private async Task ExecutarAsync(
        FluxoPego fluxo,
        CancellationTokenSource posse,
        ConcurrentDictionary<string, (FluxoPego, CancellationTokenSource)> ativos,
        SemaphoreSlim? vagas,
        CancellationToken cancellationToken)
    {
        try
        {
            if (vagas is not null)
            {
                await vagas.WaitAsync(posse.Token).ConfigureAwait(false);
            }

            try
            {
                var resultado = await execucao.ExecutarAsync(fluxo, posse.Token).ConfigureAwait(false);
                var agora = relogio.GetUtcNow();
                var reacao = PoliticaDeDesfecho.Aplicar(resultado.Desfecho, fluxo.FalhasSeguidas, agora, resultado.ProximoVencimento, (_sorteio.NextDouble() * 2) - 1);
                if (!await fluxos.GravarResultadoAsync(fluxo, resultado with { Reacao = reacao }, agora, cancellationToken).ConfigureAwait(false))
                {
                    metricas.GravacaoRecusada(transmissora);
                    GravacaoRecusada(log, fluxo.Id, fluxo.LeaseNumero);
                }
                else if (reacao.EstadoNovo == EstadosDoFluxo.EmQuarentena)
                {
                    metricas.Quarentena(transmissora);
                    EmQuarentena(log, fluxo.Id, reacao.FalhasSeguidas, resultado.CodigoDeErro ?? resultado.Desfecho);
                }
                else if (reacao.EstadoNovo == EstadosDoFluxo.Bloqueado)
                {
                    metricas.Bloqueio(reacao.Motivo!);
                    Bloqueado(log, fluxo.Id, reacao.Motivo!);
                }
            }
            finally
            {
                vagas?.Release();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // A posse se perdeu na renovação: a execução para e o resultado não é gravado.
        }
        catch (OperationCanceledException)
        {
            // O processo está parando: o lease vence e o fluxo volta à fila.
        }
#pragma warning disable CA1031 // A falha de um fluxo não derruba os outros: o lease vence e o fluxo volta à fila (spec 006 trata a política).
        catch (Exception erro)
#pragma warning restore CA1031
        {
            metricas.FalhaNaExecucao(transmissora);
            ExecucaoFalhou(log, fluxo.Id, erro.GetType().Name, erro);
        }
        finally
        {
            ativos.TryRemove(fluxo.Id, out _);
            posse.Dispose();
        }
    }

    /// <summary>Renova os leases a cada intervalo. Uma posse perdida cancela a execução daquele fluxo.</summary>
    private async Task RenovarAsync(ConcurrentDictionary<string, (FluxoPego Fluxo, CancellationTokenSource Posse)> ativos, CancellationToken fim)
    {
        try
        {
            while (true)
            {
                await Task.Delay(regras.Renovacao, relogio, fim).ConfigureAwait(false);
                var atuais = ativos.Values.ToList();
                if (atuais.Count == 0)
                {
                    continue;
                }

                var perdidos = await fluxos.RenovarAsync(atuais.ConvertAll(a => a.Fluxo), relogio.GetUtcNow() + Lease, fim).ConfigureAwait(false);
                metricas.Renovados(atuais.Count - perdidos.Count);
                if (perdidos.Count == 0)
                {
                    continue;
                }

                metricas.Perdidos(perdidos.Count);
                foreach (var id in perdidos)
                {
                    if (ativos.TryGetValue(id, out var ativo))
                    {
                        LeasePerdido(log, id);
                        await CancelarAsync(ativo.Posse).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // O ciclo terminou.
        }
    }

    private static async Task CancelarAsync(CancellationTokenSource posse)
    {
        try
        {
            await posse.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // A execução acabou no meio da renovação.
        }
    }

    [LoggerMessage(EventId = 4060, EventName = "Agendamento.GravacaoRecusada", Level = LogLevel.Warning, Message = "Gravação do fluxo {Fluxo} recusada: o lease {Numero} não é mais desta instância (RN21)")]
    private static partial void GravacaoRecusada(ILogger logger, string fluxo, long numero);

    [LoggerMessage(EventId = 4064, EventName = "Fluxos.EmQuarentena", Level = LogLevel.Warning, Message = "Fluxo {Fluxo} em quarentena depois de {Falhas} falhas seguidas (a última: {Erro}); só volta por reativação (RN51)")]
    private static partial void EmQuarentena(ILogger logger, string fluxo, int falhas, string erro);

    [LoggerMessage(EventId = 4065, EventName = "Fluxos.Bloqueado", Level = LogLevel.Warning, Message = "Fluxo {Fluxo} bloqueado ({Motivo}); só volta por reativação (RN52, RN53)")]
    private static partial void Bloqueado(ILogger logger, string fluxo, string motivo);

    [LoggerMessage(EventId = 4061, EventName = "Agendamento.LeasePerdido", Level = LogLevel.Warning, Message = "Lease do fluxo {Fluxo} perdido na renovação; a execução para")]
    private static partial void LeasePerdido(ILogger logger, string fluxo);

    [LoggerMessage(EventId = 4062, EventName = "Agendamento.ExecucaoFalhou", Level = LogLevel.Error, Message = "A execução do fluxo {Fluxo} falhou ({Tipo}); o lease vence e o fluxo volta à fila")]
    private static partial void ExecucaoFalhou(ILogger logger, string fluxo, string tipo, Exception erro);

    [LoggerMessage(EventId = 4063, EventName = "Agendamento.CicloFalhou", Level = LogLevel.Error, Message = "O ciclo da transmissora {Transmissora} falhou ({Tipo})")]
    private static partial void CicloFalhou(ILogger logger, string transmissora, string tipo, Exception erro);
}
