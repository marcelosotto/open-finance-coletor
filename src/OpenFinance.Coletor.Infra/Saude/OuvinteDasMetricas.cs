using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using OpenFinance.Coletor.Coleta.Saude;

namespace OpenFinance.Coletor.Infra.Saude;

/// <summary>
/// Ouve os contadores das specs 002 a 006 e soma, em memória, por minuto e por chave da saúde (research R1). O callback
/// roda na thread de quem mede: só monta a chave e soma num dicionário concorrente. O despejo leva as somas ao Redis.
/// </summary>
public sealed class OuvinteDasMetricas : IDisposable
{
    private static readonly HashSet<string> Medidores = new(StringComparer.Ordinal)
    {
        "OpenFinance.Coletor.Coleta",
        "OpenFinance.Coletor.Gateway",
        "OpenFinance.Coletor.Envio",
    };

    private static readonly HashSet<string> Instrumentos = new(StringComparer.Ordinal)
    {
        "coletor.coleta.coletas",
        "coletor.coleta.requisicoes",
        "coletor.coleta.quarentenas",
        "coletor.coleta.parametros_invalidos",
        "coletor.coleta.base_de_transacoes",
        "coletor.gateway.chamadas",
        "coletor.gateway.descartes",
        "coletor.envio.aceitos",
        "coletor.envio.descartes",
        "coletor.agendamento.ciclos",
    };

    private readonly TimeProvider _relogio;
    private readonly MeterListener _ouvinte;
    private ConcurrentDictionary<ChaveDoMinuto, long> _somas = new();
    private long _ultimoCiclo;

    public OuvinteDasMetricas(TimeProvider relogio)
    {
        _relogio = relogio;
        _ouvinte = new MeterListener
        {
            InstrumentPublished = (instrumento, ouvinte) =>
            {
                if (Medidores.Contains(instrumento.Meter.Name) && Instrumentos.Contains(instrumento.Name))
                {
                    ouvinte.EnableMeasurementEvents(instrumento);
                }
            },
        };
        _ouvinte.SetMeasurementEventCallback<long>(Medir);
        _ouvinte.Start();
    }

    /// <summary>A hora do último ciclo do agendador desta instância, ou nula se ele não rodou.</summary>
    public DateTimeOffset? UltimoCicloEm
    {
        get
        {
            var ticks = Interlocked.Read(ref _ultimoCiclo);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    /// <summary>Retira as somas acumuladas até agora; as medidas seguintes vão para um dicionário novo.</summary>
    public IReadOnlyDictionary<ChaveDoMinuto, long> Retirar() => Interlocked.Exchange(ref _somas, new ConcurrentDictionary<ChaveDoMinuto, long>());

    /// <summary>Devolve somas que não chegaram ao destino, para o próximo despejo tentar de novo.</summary>
    public void Devolver(IReadOnlyDictionary<ChaveDoMinuto, long> somas)
    {
        ArgumentNullException.ThrowIfNull(somas);
        foreach (var (chave, valor) in somas)
        {
            _somas.AddOrUpdate(chave, valor, (_, atual) => atual + valor);
        }
    }

    public void Dispose() => _ouvinte.Dispose();

    private static string? Etiqueta(ReadOnlySpan<KeyValuePair<string, object?>> etiquetas, string nome)
    {
        foreach (var etiqueta in etiquetas)
        {
            if (etiqueta.Key == nome)
            {
                return etiqueta.Value?.ToString();
            }
        }

        return null;
    }

    private void Medir(Instrument instrumento, long valor, ReadOnlySpan<KeyValuePair<string, object?>> etiquetas, object? estado)
    {
        var agora = _relogio.GetUtcNow();
        var minuto = agora.UtcTicks - (agora.UtcTicks % TimeSpan.TicksPerMinute);
        var transmissora = Etiqueta(etiquetas, "transmissora") ?? "-";
        switch (instrumento.Name)
        {
            case "coletor.agendamento.ciclos":
                Interlocked.Exchange(ref _ultimoCiclo, agora.UtcTicks);
                return;
            case "coletor.coleta.coletas":
                foreach (var chave in ChavesDaSaude.DaColeta(
                    transmissora,
                    Etiqueta(etiquetas, "desfecho") ?? string.Empty,
                    Etiqueta(etiquetas, "familia"),
                    Etiqueta(etiquetas, "fluxo"),
                    Etiqueta(etiquetas, "endpoint"),
                    Etiqueta(etiquetas, "codigo")))
                {
                    Somar(minuto, chave, valor);
                }

                return;
            case "coletor.coleta.requisicoes":
                if (ChavesDaSaude.DaRequisicao(transmissora, Etiqueta(etiquetas, "resultado") ?? string.Empty) is { } resposta)
                {
                    Somar(minuto, resposta, valor);
                }

                return;
            case "coletor.coleta.quarentenas":
                Somar(minuto, ChavesDaSaude.Chave(ChavesDaSaude.Quarentenas, transmissora), valor);
                return;
            case "coletor.coleta.parametros_invalidos":
                Somar(minuto, ChavesDaSaude.ParametrosInvalidos, valor);
                return;
            case "coletor.coleta.base_de_transacoes":
                Somar(minuto, ChavesDaSaude.Chave(ChavesDaSaude.BaseDeTransacoes, Etiqueta(etiquetas, "resultado") ?? "-"), valor);
                return;
            case "coletor.gateway.chamadas":
                Somar(minuto, ChavesDaSaude.Chave(ChavesDaSaude.Gateway, Etiqueta(etiquetas, "resultado") ?? "-"), valor);
                return;
            case "coletor.gateway.descartes":
                Somar(minuto, ChavesDaSaude.Chave(ChavesDaSaude.DescartesDoGateway, Etiqueta(etiquetas, "motivo") ?? "-"), valor);
                return;
            case "coletor.envio.aceitos":
                Somar(minuto, ChavesDaSaude.Chave(ChavesDaSaude.Aceites, Etiqueta(etiquetas, "destino") ?? "-"), valor);
                return;
            default:
                Somar(minuto, ChavesDaSaude.Chave(ChavesDaSaude.Descartes, Etiqueta(etiquetas, "destino") ?? "-", Etiqueta(etiquetas, "motivo") ?? "-"), valor);
                return;
        }
    }

    private void Somar(long minuto, string chave, long valor) =>
        _somas.AddOrUpdate(new ChaveDoMinuto(new DateTimeOffset(minuto, TimeSpan.Zero), chave), valor, (_, atual) => atual + valor);
}

/// <summary>Um minuto e uma chave da saúde.</summary>
public readonly record struct ChaveDoMinuto(DateTimeOffset Minuto, string Chave);
