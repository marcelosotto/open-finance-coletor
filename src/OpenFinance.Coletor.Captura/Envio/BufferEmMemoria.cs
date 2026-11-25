using System.Threading.Channels;
using OpenFinance.Coletor.Captura.Envio.Dominio;

namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>
/// Buffer em memória, o padrão dos sistemas da instituição (ADR-005, research R5). A gravação nunca
/// espera: com o destino no limite, o evento novo vai para o descarte como <c>fila_cheia</c> (RN05).
/// Uma queda do processo perde o que está aqui, sem contagem exata (R14).
/// </summary>
public sealed class BufferEmMemoria : IBufferDeEnvio
{
    private readonly Dictionary<Destino, Fila> _filas;

    public BufferEmMemoria(OpcoesDoEnvio opcoes)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        _filas = Enum.GetValues<Destino>().ToDictionary(d => d, _ => new Fila(opcoes.LimiteDaFila));
    }

    public ValueTask<MotivoDeDescarte?> GravarAsync(EventoNoBuffer item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        return ValueTask.FromResult(_filas[item.Destino].TentarGravar(item) ? (MotivoDeDescarte?)null : MotivoDeDescarte.FilaCheia);
    }

    public ValueTask<IReadOnlyList<EventoNoBuffer>> ReservarLoteAsync(Destino destino, LimitesDoLote limites, TimeSpan maxEspera, DateTimeOffset agora, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_filas[destino].Reservar(limites, maxEspera, agora));

    public ValueTask ConfirmarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> aceitos, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        _filas[destino].Remover(aceitos);
        return ValueTask.CompletedTask;
    }

    public ValueTask DescartarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> itens, MotivoDeDescarte motivo, string? motivoDoIngestor, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        _filas[destino].Remover(itens);
        return ValueTask.CompletedTask;
    }

    public ValueTask DevolverAsync(Destino destino, IReadOnlyList<EventoNoBuffer> itens, DateTimeOffset proximaTentativa, CancellationToken cancellationToken)
    {
        _filas[destino].Devolver(itens, proximaTentativa);
        return ValueTask.CompletedTask;
    }

    public ValueTask<IReadOnlyList<EventoNoBuffer>> VencidosAsync(Destino destino, DateTimeOffset agora, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_filas[destino].Vencidos(agora));

    public ValueTask<long> TamanhoAsync(Destino destino, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_filas[destino].Tamanho);

    /// <summary>
    /// A fila de um destino. A gravação só incrementa o contador e escreve num canal sem limite, sem
    /// trava. O resto (pendentes e em voo) só é tocado pelo enviador daquele destino.
    /// </summary>
    private sealed class Fila(int limite)
    {
        private readonly Channel<EventoNoBuffer> _entrada = Channel.CreateUnbounded<EventoNoBuffer>(new UnboundedChannelOptions { SingleReader = true });
        private readonly List<EventoNoBuffer> _pendentes = [];
        private readonly HashSet<Guid> _emVoo = [];
        private long _tamanho;

        public long Tamanho => Interlocked.Read(ref _tamanho);

        public bool TentarGravar(EventoNoBuffer item)
        {
            if (Interlocked.Increment(ref _tamanho) > limite)
            {
                Interlocked.Decrement(ref _tamanho);
                return false;
            }

            _entrada.Writer.TryWrite(item);
            return true;
        }

        public IReadOnlyList<EventoNoBuffer> Reservar(LimitesDoLote limites, TimeSpan maxEspera, DateTimeOffset agora)
        {
            Drenar();
            var correlacoesEmVoo = _pendentes
                .Where(p => _emVoo.Contains(p.EventId) && p.CorrelationId is not null)
                .Select(p => p.CorrelationId!)
                .ToHashSet(StringComparer.Ordinal);
            var prontos = _pendentes.Where(p => !_emVoo.Contains(p.EventId));
            var liberados = OrdemPorPaginacao.Liberados(prontos, correlacoesEmVoo)
                .Where(p => p.ProximaTentativaEm <= agora && p.PrazoAte > agora)
                .ToList();
            var lote = MontagemDoLote.Montar(liberados, limites);
            var doMesmoTipo = lote.Count == 0 ? 0 : liberados.Count(l => l.EventType == lote[0].EventType);
            if (!MontagemDoLote.DeveEnviar(lote, limites, agora, maxEspera, doMesmoTipo))
            {
                return [];
            }

            foreach (var item in lote)
            {
                _emVoo.Add(item.EventId);
            }

            return lote;
        }

        public void Remover(IReadOnlyList<EventoNoBuffer> itens)
        {
            var ids = itens.Select(i => i.EventId).ToHashSet();
            var removidos = _pendentes.RemoveAll(p => ids.Contains(p.EventId));
            _emVoo.ExceptWith(ids);
            Interlocked.Add(ref _tamanho, -removidos);
        }

        public void Devolver(IReadOnlyList<EventoNoBuffer> itens, DateTimeOffset proximaTentativa)
        {
            foreach (var item in itens)
            {
                item.Tentativas++;
                item.ProximaTentativaEm = proximaTentativa;
                _emVoo.Remove(item.EventId);
            }
        }

        public IReadOnlyList<EventoNoBuffer> Vencidos(DateTimeOffset agora)
        {
            Drenar();
            return [.. _pendentes.Where(p => !_emVoo.Contains(p.EventId) && p.PrazoAte <= agora)];
        }

        private void Drenar()
        {
            while (_entrada.Reader.TryRead(out var item))
            {
                _pendentes.Add(item);
            }
        }
    }
}
