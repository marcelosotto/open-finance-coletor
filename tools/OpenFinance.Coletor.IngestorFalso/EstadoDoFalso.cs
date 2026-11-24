using System.Text.Json;
using OpenFinance.Coletor.Contrato;

namespace OpenFinance.Coletor.IngestorFalso;

/// <summary>Uma resposta programada em <c>/_falso/roteiro</c>.</summary>
public sealed record PassoDoRoteiro
{
    public int Status { get; init; } = 202;

    /// <summary>Valor literal do cabeçalho <c>Retry-After</c> (segundos ou data HTTP).</summary>
    public string? RetryAfter { get; init; }

    public int AtrasoMs { get; init; }

    public IReadOnlyList<Recusa>? Rejected { get; init; }

    /// <summary>Quantas requisições seguidas recebem este passo.</summary>
    public int Vezes { get; init; } = 1;

    /// <summary>Fecha a conexão sem responder.</summary>
    public bool Queda { get; init; }
}

/// <summary>Um evento aceito, como aparece em <c>/_falso/recebidos</c>.</summary>
public sealed record EventoRecebido(string EventId, string EventType, string? CorrelationId, int? Page, DateTimeOffset Em, JsonElement Evento);

/// <summary>Uma requisição recebida, como aparece em <c>/_falso/tentativas</c>.</summary>
public sealed record TentativaRecebida(DateTimeOffset Em, string EventType, int Eventos, int Status);

/// <summary>Roteiro, recebidos e tentativas, em memória.</summary>
public sealed class EstadoDoFalso
{
    private readonly Lock _trava = new();
    private readonly LinkedList<PassoDoRoteiro> _roteiro = new();
    private readonly List<EventoRecebido> _recebidos = [];
    private readonly List<TentativaRecebida> _tentativas = [];

    public void Programar(IEnumerable<PassoDoRoteiro> passos)
    {
        ArgumentNullException.ThrowIfNull(passos);
        lock (_trava)
        {
            foreach (var passo in passos)
            {
                _roteiro.AddLast(passo);
            }
        }
    }

    /// <summary>O próximo passo do roteiro, ou nulo quando o roteiro acabou.</summary>
    public PassoDoRoteiro? Proximo()
    {
        lock (_trava)
        {
            var primeiro = _roteiro.First;
            if (primeiro is null)
            {
                return null;
            }

            var passo = primeiro.Value;
            if (passo.Vezes <= 1)
            {
                _roteiro.RemoveFirst();
            }
            else
            {
                primeiro.Value = passo with { Vezes = passo.Vezes - 1 };
            }

            return passo;
        }
    }

    public void Receber(EventoRecebido evento)
    {
        lock (_trava)
        {
            _recebidos.Add(evento);
        }
    }

    public void Registrar(TentativaRecebida tentativa)
    {
        lock (_trava)
        {
            _tentativas.Add(tentativa);
        }
    }

    public IReadOnlyList<EventoRecebido> Recebidos()
    {
        lock (_trava)
        {
            return [.. _recebidos];
        }
    }

    public IReadOnlyList<TentativaRecebida> Tentativas()
    {
        lock (_trava)
        {
            return [.. _tentativas];
        }
    }

    public void Zerar()
    {
        lock (_trava)
        {
            _roteiro.Clear();
            _recebidos.Clear();
            _tentativas.Clear();
        }
    }
}
