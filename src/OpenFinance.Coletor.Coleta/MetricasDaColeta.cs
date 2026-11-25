using System.Diagnostics.Metrics;

namespace OpenFinance.Coletor.Coleta;

/// <summary>As métricas da base de consentimentos, da conferência e do agendador (FR-022, research R14).</summary>
public sealed class MetricasDaColeta : IDisposable
{
    public const string NomeDoMedidor = "OpenFinance.Coletor.Coleta";

    private readonly Meter _medidor;
    private readonly Counter<long> _eventos;
    private readonly Histogram<double> _duracao;
    private readonly Counter<long> _falhas;
    private readonly Counter<long> _ausentes;
    private readonly Counter<long> _falhasDoConsumo;
    private readonly bool _dono;

    public MetricasDaColeta(IMeterFactory? fabrica = null)
    {
        _dono = fabrica is null;
        _medidor = fabrica?.Create(NomeDoMedidor) ?? new Meter(NomeDoMedidor);
        _eventos = _medidor.CreateCounter<long>("coletor.consentimentos.versoes", description: "Versões de consentimento lidas, por resultado e origem.");
        _duracao = _medidor.CreateHistogram<double>("coletor.consentimentos.conferencia.duracao", "s", "Duração de cada rodada da conferência.");
        _falhas = _medidor.CreateCounter<long>("coletor.consentimentos.conferencia.falhas", description: "Rodadas da conferência que falharam.");
        _ausentes = _medidor.CreateCounter<long>("coletor.consentimentos.ausentes", description: "Consentimentos ativos ausentes da lista inteira.");
        _falhasDoConsumo = _medidor.CreateCounter<long>("coletor.consentimentos.consumo.falhas", description: "Falhas ao ler ou gravar um evento de consentimento.");
    }

    /// <summary>Uma versão lida: <c>gravado</c>, <c>sem_mudanca</c> ou <c>evento_invalido</c>, vinda do <c>evento</c> ou da <c>lista</c>.</summary>
    public void VersaoLida(string resultado, string origem) =>
        _eventos.Add(1, new KeyValuePair<string, object?>("resultado", resultado), new KeyValuePair<string, object?>("origem", origem));

    public void ConferenciaTerminada(string tipo, TimeSpan duracao, bool sucesso)
    {
        var etiqueta = new KeyValuePair<string, object?>("tipo", tipo);
        _duracao.Record(duracao.TotalSeconds, etiqueta);
        if (!sucesso)
        {
            _falhas.Add(1, etiqueta);
        }
    }

    public void Ausentes(int quantidade) => _ausentes.Add(quantidade);

    public void FalhaDoConsumo() => _falhasDoConsumo.Add(1);

    public void Dispose()
    {
        if (_dono)
        {
            _medidor.Dispose();
        }
    }
}
