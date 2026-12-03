using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace OpenFinance.Coletor.Testes.Compartilhado;

/// <summary>Lê as medidas de um <see cref="IMeterFactory"/> só deste teste.</summary>
internal sealed class Medidas : IDisposable
{
    private readonly ServiceProvider _servicos;
    private readonly MeterListener _ouvinte = new();
    private readonly List<(string Nome, double Valor, KeyValuePair<string, object?>[] Tags)> _medidas = [];

    public Medidas()
    {
        _servicos = new ServiceCollection().AddMetrics().BuildServiceProvider();
        Fabrica = _servicos.GetRequiredService<IMeterFactory>();
        _ouvinte.InstrumentPublished = (instrumento, ouvinte) =>
        {
            if (ReferenceEquals(instrumento.Meter.Scope, Fabrica))
            {
                ouvinte.EnableMeasurementEvents(instrumento);
            }
        };
        _ouvinte.SetMeasurementEventCallback<long>((i, v, t, _) => Guardar(i.Name, v, t));
        _ouvinte.SetMeasurementEventCallback<double>((i, v, t, _) => Guardar(i.Name, v, t));
        _ouvinte.Start();
    }

    public IMeterFactory Fabrica { get; }

    public IReadOnlyCollection<string> Nomes
    {
        get
        {
            lock (_medidas)
            {
                return [.. _medidas.Select(m => m.Nome).Distinct()];
            }
        }
    }

    public double Soma(string nome, params (string Chave, string Valor)[] filtros)
    {
        lock (_medidas)
        {
            return _medidas
                .Where(m => m.Nome == nome && filtros.All(f => m.Tags.Any(t => t.Key == f.Chave && Equals(t.Value?.ToString(), f.Valor))))
                .Sum(m => m.Valor);
        }
    }

    /// <summary>O total das medidas de um instrumento com as etiquetas dadas.</summary>
    public double Total(string nome, params (string Chave, string Valor)[] filtros)
    {
        lock (_medidas)
        {
            return _medidas
                .Where(m => m.Nome == nome && filtros.All(f => m.Tags.Any(t => t.Key == f.Chave && Equals(t.Value?.ToString(), f.Valor))))
                .Sum(m => m.Valor);
        }
    }

    public IReadOnlyList<double> Valores(string nome)
    {
        lock (_medidas)
        {
            return [.. _medidas.Where(m => m.Nome == nome).Select(m => m.Valor)];
        }
    }

    public void ObservarAgora() => _ouvinte.RecordObservableInstruments();

    public void Dispose()
    {
        _ouvinte.Dispose();
        _servicos.Dispose();
    }

    private void Guardar(string nome, double valor, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        lock (_medidas)
        {
            _medidas.Add((nome, valor, tags.ToArray()));
        }
    }
}
