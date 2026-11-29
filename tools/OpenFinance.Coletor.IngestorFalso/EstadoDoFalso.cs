using System.Text.Json;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;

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

/// <summary>
/// Eventos <c>chamada.capturada</c> de uma origem, transmissora e endpoint num minuto cheio do <c>timestamp</c> da chamada,
/// como aparece em <c>/_falso/contagem</c> (spec 010). Sem pseudônimo nem <c>consentId</c>.
/// </summary>
public sealed record ContagemPorMinuto(string Source, string ServerOrgId, string Endpoint, DateTimeOffset Minuto, long Eventos);

/// <summary>Roteiro, recebidos, tentativas e contagem por minuto, em memória.</summary>
/// <param name="guardarAte">Teto de eventos guardados em <c>/_falso/recebidos</c>; nulo guarda todos. A contagem não tem teto.</param>
public sealed class EstadoDoFalso(int? guardarAte = null)
{
    private readonly Lock _trava = new();
    private readonly LinkedList<PassoDoRoteiro> _roteiro = new();
    private readonly List<EventoRecebido> _recebidos = [];
    private readonly List<TentativaRecebida> _tentativas = [];
    private readonly Dictionary<(string, string, string, DateTimeOffset), long> _contagem = [];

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
        ArgumentNullException.ThrowIfNull(evento);
        var chave = Chave(evento);
        lock (_trava)
        {
            if (guardarAte is not { } teto || _recebidos.Count < teto)
            {
                _recebidos.Add(evento);
            }

            if (chave is { } c)
            {
                _contagem[c] = _contagem.GetValueOrDefault(c) + 1;
            }
        }
    }

    public IReadOnlyList<ContagemPorMinuto> Contagem()
    {
        lock (_trava)
        {
            return [.. _contagem
                .Select(p => new ContagemPorMinuto(p.Key.Item1, p.Key.Item2, p.Key.Item3, p.Key.Item4, p.Value))
                .OrderBy(c => c.Minuto).ThenBy(c => c.Source, StringComparer.Ordinal).ThenBy(c => c.ServerOrgId, StringComparer.Ordinal).ThenBy(c => c.Endpoint, StringComparer.Ordinal)];
        }
    }

    /// <summary>A chave da contagem; nula quando o evento não é <c>chamada.capturada</c> ou não tem um <c>timestamp</c> válido.</summary>
    private static (string, string, string, DateTimeOffset)? Chave(EventoRecebido evento)
    {
        var json = evento.Evento;
        if (evento.EventType != TiposDeEvento.ChamadaCapturada || json.ValueKind != JsonValueKind.Object
            || !json.TryGetProperty("timestamp", out var t) || t.ValueKind != JsonValueKind.String || !t.TryGetDateTimeOffset(out var instante))
        {
            return null;
        }

        string Texto(string nome) => json.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;
        var utc = instante.ToUniversalTime();
        var minuto = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, TimeSpan.Zero);
        return (Texto("source"), Texto("serverOrgId"), Texto("endpoint"), minuto);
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
            _contagem.Clear();
        }
    }
}
