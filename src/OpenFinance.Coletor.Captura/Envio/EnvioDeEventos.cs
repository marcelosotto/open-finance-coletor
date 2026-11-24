using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Captura.Envio.Dominio;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Contrato.Serializacao;

namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>A entrada do envio, usada pela captura (spec 003) e pela coleta ativa (spec 005).</summary>
public interface IEnvioDeEventos
{
    /// <summary>
    /// Para o buffer em memória. Nunca espera nem lança exceção (G1). Devolve falso quando o evento foi
    /// para o descarte, contado e alertado.
    /// </summary>
    bool TentarEnfileirar(Evento evento);

    /// <summary>Para o buffer durável: volta depois de o evento estar gravado. Falso quando foi para o descarte.</summary>
    ValueTask<bool> GravarAsync(Evento evento, CancellationToken cancellationToken);

    /// <summary>O <c>environment</c> e o <c>producer</c> que todo evento deve levar (FR-005).</summary>
    IdentidadeDoProdutor Identidade { get; }
}

/// <summary>Põe o evento no buffer do destino do seu tipo (FR-007), com o prazo de envio (RN63).</summary>
public sealed partial class EnvioDeEventos : IEnvioDeEventos
{
    private static long _ultimaSequencia;

    private readonly IBufferDeEnvio _buffer;
    private readonly OpcoesDoEnvio _opcoes;
    private readonly TimeProvider _relogio;
    private readonly MetricasDoEnvio _metricas;
    private readonly ILogger<EnvioDeEventos> _log;
    private readonly ConcurrentDictionary<(Destino, MotivoDeDescarte), AlertaAgregado> _alertas = new();

    public EnvioDeEventos(IBufferDeEnvio buffer, OpcoesDoEnvio opcoes, TimeProvider relogio, MetricasDoEnvio metricas, ILogger<EnvioDeEventos> log)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        _buffer = buffer;
        _opcoes = opcoes;
        _relogio = relogio;
        _metricas = metricas;
        _log = log;
        Identidade = CriarIdentidade(opcoes);
    }

    public IdentidadeDoProdutor Identidade { get; }

    public bool TentarEnfileirar(Evento evento)
    {
        try
        {
            var item = Criar(evento);
            var gravacao = _buffer.GravarAsync(item, CancellationToken.None);
            if (gravacao.IsCompletedSuccessfully)
            {
                return Contar(item.Destino, gravacao.Result);
            }

            _ = ObservarAsync(item.Destino, gravacao);
            return true;
        }
#pragma warning disable CA1031 // Enfileirar nunca lança exceção para quem observa a chamada (RN05, G1).
        catch (Exception erro)
#pragma warning restore CA1031
        {
            FalhaAoEnfileirar(_log, evento?.EventType ?? "(nulo)", erro);
            return false;
        }
    }

    public async ValueTask<bool> GravarAsync(Evento evento, CancellationToken cancellationToken)
    {
        var item = Criar(evento);
        return Contar(item.Destino, await _buffer.GravarAsync(item, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>O <c>producer</c>: <c>{sistema}/{versão da biblioteca}/{instância}</c> (research R13).</summary>
    internal static IdentidadeDoProdutor CriarIdentidade(OpcoesDoEnvio opcoes)
    {
        var versao = typeof(EnvioDeEventos).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var mais = versao.IndexOf('+', StringComparison.Ordinal);
        versao = mais >= 0 ? versao[..mais] : versao;
        var instancia = System.Environment.GetEnvironmentVariable("HOSTNAME") is { Length: > 0 } nome ? nome : System.Environment.MachineName;
        return new IdentidadeDoProdutor(opcoes.Ambiente, $"{opcoes.Produtor.Sistema}/{versao}/{instancia}");
    }

    private EventoNoBuffer Criar(Evento evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        var agora = _relogio.GetUtcNow();
        return new EventoNoBuffer
        {
            EventId = evento.EventId,
            Destino = Roteamento.DestinoDe(evento.EventType),
            EventType = evento.EventType,
            CorrelationId = evento.ChaveDeOrdem,
            Sequencia = ProximaSequencia(agora),
            Json = SerializadorDeEventos.ParaJson(evento),
            ProducedAt = evento.ProducedAt,
            GravadoEm = agora,
            PrazoAte = agora + _opcoes.Repeticao.Prazo,
            ProximaTentativaEm = agora,
        };
    }

    /// <summary>Crescente no processo, mesmo com o relógio parado: as páginas de uma paginação saem do mesmo processo.</summary>
    private static long ProximaSequencia(DateTimeOffset agora)
    {
        while (true)
        {
            var ultima = Interlocked.Read(ref _ultimaSequencia);
            var proxima = Math.Max(ultima + 1, agora.UtcTicks);
            if (Interlocked.CompareExchange(ref _ultimaSequencia, proxima, ultima) == ultima)
            {
                return proxima;
            }
        }
    }

    private bool Contar(Destino destino, MotivoDeDescarte? descarte)
    {
        if (descarte is not { } motivo)
        {
            return true;
        }

        _metricas.Descartados(destino, motivo, 1);
        var alerta = _alertas.GetOrAdd((destino, motivo), _ => new AlertaAgregado());
        if (alerta.Somar(_relogio.GetUtcNow()) is { } quantidade)
        {
            LogDoEnvio.Descarte(_log, quantidade, destino, motivo.Texto(), null);
        }

        return false;
    }

    private async Task ObservarAsync(Destino destino, ValueTask<MotivoDeDescarte?> gravacao)
    {
        try
        {
            Contar(destino, await gravacao.ConfigureAwait(false));
        }
#pragma warning disable CA1031 // A gravação em segundo plano não pode derrubar o processo.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            FalhaAoEnfileirar(_log, destino.Texto(), erro);
        }
    }

    [LoggerMessage(EventId = 2010, EventName = "Envio.FalhaAoEnfileirar", Level = LogLevel.Error, Message = "Falha ao enfileirar um evento {Tipo}")]
    private static partial void FalhaAoEnfileirar(ILogger logger, string tipo, Exception erro);

    /// <summary>
    /// Um descarte por evento pode chegar a milhares por segundo. O log de alerta sai no primeiro e,
    /// depois, no máximo a cada 10 s, com a soma do período. A métrica conta cada um.
    /// </summary>
    private sealed class AlertaAgregado
    {
        private static readonly TimeSpan Janela = TimeSpan.FromSeconds(10);
        private readonly Lock _trava = new();
        private DateTimeOffset _ultimoLog = DateTimeOffset.MinValue;
        private int _acumulado;

        public int? Somar(DateTimeOffset agora)
        {
            lock (_trava)
            {
                _acumulado++;
                if (agora - _ultimoLog < Janela)
                {
                    return null;
                }

                var quantidade = _acumulado;
                _acumulado = 0;
                _ultimoLog = agora;
                return quantidade;
            }
        }
    }
}
