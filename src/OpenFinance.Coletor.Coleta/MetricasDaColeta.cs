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
    private readonly Counter<long> _pegos;
    private readonly Counter<long> _renovados;
    private readonly Counter<long> _perdidos;
    private readonly Counter<long> _recusadas;
    private readonly Counter<long> _falhasDaExecucao;
    private readonly Counter<long> _coletas;
    private readonly Counter<long> _requisicoes;
    private readonly Counter<long> _esperasDeFicha;
    private readonly Counter<long> _reservas;
    private readonly Counter<long> _consumoDosProdutos;
    private readonly Counter<long> _paginasNaBase;
    private readonly Counter<long> _quarentenas;
    private readonly Counter<long> _bloqueios;
    private readonly Counter<long> _parametrosInvalidos;
    private readonly Counter<long> _tokenRecusado;
    private readonly Counter<long> _reativacoes;
    private readonly Counter<long> _configuracoes;
    private readonly Counter<long> _ciclos;
    private readonly Counter<long> _alertas;
    private readonly Counter<long> _fotos;
    private readonly bool _dono;
    private Func<IEnumerable<Measurement<long>>> _porEstado = () => [];
    private Func<IEnumerable<Measurement<long>>> _vencidos = () => [];

    public MetricasDaColeta(IMeterFactory? fabrica = null)
    {
        _dono = fabrica is null;
        _medidor = fabrica?.Create(NomeDoMedidor) ?? new Meter(NomeDoMedidor);
        _eventos = _medidor.CreateCounter<long>("coletor.consentimentos.versoes", description: "Versões de consentimento lidas, por resultado e origem.");
        _duracao = _medidor.CreateHistogram<double>("coletor.consentimentos.conferencia.duracao", "s", "Duração de cada rodada da conferência.");
        _falhas = _medidor.CreateCounter<long>("coletor.consentimentos.conferencia.falhas", description: "Rodadas da conferência que falharam.");
        _ausentes = _medidor.CreateCounter<long>("coletor.consentimentos.ausentes", description: "Consentimentos ativos ausentes da lista inteira.");
        _falhasDoConsumo = _medidor.CreateCounter<long>("coletor.consentimentos.consumo.falhas", description: "Falhas ao ler ou gravar um evento de consentimento.");
        _pegos = _medidor.CreateCounter<long>("coletor.fluxos.pegos", description: "Fluxos pegos por claim, por transmissora.");
        _renovados = _medidor.CreateCounter<long>("coletor.leases.renovados", description: "Leases renovados enquanto a instância trabalha.");
        _perdidos = _medidor.CreateCounter<long>("coletor.leases.perdidos", description: "Leases perdidos no meio da execução: a execução é cancelada.");
        _recusadas = _medidor.CreateCounter<long>("coletor.fluxos.gravacoes_recusadas", description: "Gravações de resultado recusadas porque o lease não era mais da instância (RN21).");
        _falhasDaExecucao = _medidor.CreateCounter<long>("coletor.fluxos.falhas_na_execucao", description: "Execuções que lançaram erro: o lease vence e o fluxo volta à fila.");
        _coletas = _medidor.CreateCounter<long>("coletor.coleta.coletas", description: "Coletas terminadas, por desfecho, família e transmissora.");
        _requisicoes = _medidor.CreateCounter<long>("coletor.coleta.requisicoes", description: "Requisições ao proxy, por status ou desfecho e transmissora.");
        _esperasDeFicha = _medidor.CreateCounter<long>("coletor.coleta.esperas_de_ficha", description: "Vezes que a coleta esperou o minuto seguinte por falta de ficha de TPM.");
        _reservas = _medidor.CreateCounter<long>("coletor.coleta.reservas", description: "Reservas de cota, por resultado (aceita, teto).");
        _consumoDosProdutos = _medidor.CreateCounter<long>("coletor.coleta.consumo_dos_produtos", description: "Respostas 2XX dos produtos contadas na cota, por resultado (contada, perdida).");
        _paginasNaBase = _medidor.CreateCounter<long>("coletor.coleta.base_de_transacoes", description: "Páginas gravadas na base de transações, por resultado (gravada, falha).");
        _quarentenas = _medidor.CreateCounter<long>("coletor.coleta.quarentenas", description: "Fluxos que entraram em quarentena pela quinta falha seguida, por transmissora (RN51).");
        _bloqueios = _medidor.CreateCounter<long>("coletor.coleta.bloqueios", description: "Fluxos bloqueados pela coleta, por motivo (RN52, RN53).");
        _parametrosInvalidos = _medidor.CreateCounter<long>("coletor.coleta.parametros_invalidos", description: "422 de parâmetro: defeito do Coletor ou do catálogo, por endpoint e código (RN54).");
        _tokenRecusado = _medidor.CreateCounter<long>("coletor.coleta.token_recusado", description: "Coletas encerradas porque o proxy recusou o token duas vezes.");
        _reativacoes = _medidor.CreateCounter<long>("coletor.fluxos.reativacoes", description: "Fluxos reativados ou recusados na reativação, por resultado (RN55).");
        _configuracoes = _medidor.CreateCounter<long>("coletor.fluxos.configuracoes", description: "Mudanças da configuração de fluxos, por resultado (gravada, recusada, versao_antiga).");
        _ciclos = _medidor.CreateCounter<long>("coletor.agendamento.ciclos", description: "Ciclos do laço de cada transmissora: a saúde guarda a hora do último (RN80).");
        _alertas = _medidor.CreateCounter<long>("coletor.saude.alertas", description: "Alertas abertos e resolvidos, por tipo, nível e ação (RN89).");
        _fotos = _medidor.CreateCounter<long>("coletor.saude.fotos", description: "Fotos do minuto gravadas por esta instância (RN83).");
        _medidor.CreateObservableGauge("coletor.consentimentos.por_estado", () => _porEstado(), description: "Consentimentos na base, por estado.");
        _medidor.CreateObservableGauge("coletor.fluxos.vencidos", () => _vencidos(), description: "Fluxos na fila e vencidos, por transmissora.");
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

    public void Pegos(string transmissora, int quantidade) => _pegos.Add(quantidade, new KeyValuePair<string, object?>("transmissora", transmissora));

    public void Renovados(int quantidade) => _renovados.Add(quantidade);

    public void Perdidos(int quantidade) => _perdidos.Add(quantidade);

    public void GravacaoRecusada(string transmissora) => _recusadas.Add(1, new KeyValuePair<string, object?>("transmissora", transmissora));

    public void FalhaNaExecucao(string transmissora) => _falhasDaExecucao.Add(1, new KeyValuePair<string, object?>("transmissora", transmissora));

    public void Coleta(string desfecho, string familia, string transmissora) => Coleta(desfecho, familia, transmissora, null, null, null);

    /// <summary>Uma coleta terminada, com o fluxo, o endpoint e o código, para o zoom dos erros (RN95).</summary>
    public void Coleta(string desfecho, string familia, string transmissora, string? fluxo, string? endpoint, string? codigo)
    {
        var etiquetas = new System.Diagnostics.TagList
        {
            { "desfecho", desfecho },
            { "familia", familia },
            { "transmissora", transmissora },
        };
        if (fluxo is not null)
        {
            etiquetas.Add("fluxo", fluxo);
            etiquetas.Add("endpoint", endpoint ?? "-");
            etiquetas.Add("codigo", codigo ?? "-");
        }

        _coletas.Add(1, etiquetas);
    }

    public void Requisicao(string resultado, string transmissora) =>
        _requisicoes.Add(1, new KeyValuePair<string, object?>("resultado", resultado), new KeyValuePair<string, object?>("transmissora", transmissora));

    /// <summary>Um alerta <c>aberto</c> ou <c>resolvido</c> (FR-016).</summary>
    public void Alerta(string tipo, string nivel, string acao) =>
        _alertas.Add(
            1,
            new KeyValuePair<string, object?>("tipo", tipo),
            new KeyValuePair<string, object?>("nivel", nivel),
            new KeyValuePair<string, object?>("acao", acao));

    /// <summary>Esta instância gravou a foto do minuto.</summary>
    public void FotoGravada() => _fotos.Add(1);

    /// <summary>Um ciclo do laço de uma transmissora terminou (com ou sem fluxo).</summary>
    public void Ciclo(string transmissora) => _ciclos.Add(1, new KeyValuePair<string, object?>("transmissora", transmissora));

    public void EsperaDeFicha() => _esperasDeFicha.Add(1);

    public void Reserva(string resultado) => _reservas.Add(1, new KeyValuePair<string, object?>("resultado", resultado));

    public void ConsumoDosProdutos(string resultado) => _consumoDosProdutos.Add(1, new KeyValuePair<string, object?>("resultado", resultado));

    public void Quarentena(string transmissora) => _quarentenas.Add(1, new KeyValuePair<string, object?>("transmissora", transmissora));

    public void Bloqueio(string motivo) => _bloqueios.Add(1, new KeyValuePair<string, object?>("motivo", motivo));

    public void ParametroInvalido(string endpoint, string codigo) =>
        _parametrosInvalidos.Add(1, new KeyValuePair<string, object?>("endpoint", endpoint), new KeyValuePair<string, object?>("codigo", codigo));

    public void TokenRecusado() => _tokenRecusado.Add(1);

    public void Reativacao(string resultado) => _reativacoes.Add(1, new KeyValuePair<string, object?>("resultado", resultado));

    public void Configuracao(string resultado) => _configuracoes.Add(1, new KeyValuePair<string, object?>("resultado", resultado));

    public void PaginaNaBase(string resultado) => _paginasNaBase.Add(1, new KeyValuePair<string, object?>("resultado", resultado));

    /// <summary>A última contagem periódica (T064): consentimentos por estado e fluxos vencidos por transmissora.</summary>
    public void Contagem(IReadOnlyDictionary<string, long> porEstado, IReadOnlyDictionary<string, long> vencidos)
    {
        var estados = porEstado.Select(e => new Measurement<long>(e.Value, new KeyValuePair<string, object?>("estado", e.Key))).ToList();
        var fila = vencidos.Select(v => new Measurement<long>(v.Value, new KeyValuePair<string, object?>("transmissora", v.Key))).ToList();
        _porEstado = () => estados;
        _vencidos = () => fila;
    }

    public void Dispose()
    {
        if (_dono)
        {
            _medidor.Dispose();
        }
    }
}
