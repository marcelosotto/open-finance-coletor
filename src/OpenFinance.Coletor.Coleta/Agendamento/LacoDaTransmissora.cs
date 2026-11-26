using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Agendamento;

/// <summary>
/// O laço de uma transmissora nesta instância (RN20 a RN22, research R7): claim de até N fluxos, execução com
/// concorrência limitada, renovação dos leases enquanto trabalha e gravação do resultado com a cerca do número.
/// Sem fluxo vencido, espera o intervalo curto. Uma transmissora lenta só ocupa o próprio laço. Antes de gravar, a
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

    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            int pegos;
            try
            {
                pegos = await CicloAsync(cancellationToken).ConfigureAwait(false);
                metricas.Ciclo(transmissora);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Uma falha do ciclo não derruba o laço: alerta e tenta depois da espera.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                CicloFalhou(log, transmissora, erro.GetType().Name, erro);
                pegos = 0;
            }

            if (pegos == 0)
            {
                try
                {
                    await Task.Delay(regras.Espera, relogio, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Um claim e a execução dos fluxos pegos. Devolve quantos foram pegos.</summary>
    public async Task<int> CicloAsync(CancellationToken cancellationToken)
    {
        if (viva?.Desligada(transmissora) == true)
        {
            // A transmissora desligada no cadastro fica fora do claim (spec 008, research R3).
            return 0;
        }

        var agora = relogio.GetUtcNow();
        var pegos = await fluxos.PegarAsync(transmissora, Teto, instancia.Nome, agora, agora + Lease, cancellationToken).ConfigureAwait(false);
        if (pegos.Count == 0)
        {
            return 0;
        }

        metricas.Pegos(transmissora, pegos.Count);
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

    private async Task ExecutarAsync(
        FluxoPego fluxo,
        CancellationTokenSource posse,
        ConcurrentDictionary<string, (FluxoPego, CancellationTokenSource)> ativos,
        SemaphoreSlim vagas,
        CancellationToken cancellationToken)
    {
        try
        {
            await vagas.WaitAsync(posse.Token).ConfigureAwait(false);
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
                vagas.Release();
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
