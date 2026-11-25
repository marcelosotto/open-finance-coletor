using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Captura.Envio.Dominio;

namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>Situação de um destino (data-model.md, estados de um destino).</summary>
public enum SituacaoDoDestino
{
    Ativo,
    Esperando,
    Pausado401,
    SemUrl,
}

/// <summary>A situação de cada destino, para a prontidão (FR-025).</summary>
public interface IEstadoDoEnvio
{
    SituacaoDoDestino Situacao(Destino destino);
}

/// <summary>O sorteio da variação da espera (research R8). Nos testes, com semente fixa.</summary>
public sealed class SorteioDoEnvio(Func<double> proximo)
{
    public double Proximo() => proximo();
}

/// <summary>
/// O enviador (C4 — Envio): um laço por destino, independentes (FR-008). Cada volta desiste do que
/// passou do prazo, reserva um lote, envia e trata a resposta pela tabela do research R9.
/// </summary>
public sealed partial class EnviadorDeEventos : BackgroundService, IEstadoDoEnvio
{
    private readonly IBufferDeEnvio _buffer;
    private readonly IClienteDeIngestor _cliente;
    private readonly OpcoesDoEnvio _opcoes;
    private readonly TimeProvider _relogio;
    private readonly SorteioDoEnvio _sorteio;
    private readonly MetricasDoEnvio _metricas;
    private readonly ControleDeVazao _vazao;
    private readonly ILogger<EnviadorDeEventos> _log;
    private readonly Dictionary<Destino, EstadoDoDestino> _estados;

    public EnviadorDeEventos(
        IBufferDeEnvio buffer,
        IClienteDeIngestor cliente,
        OpcoesDoEnvio opcoes,
        TimeProvider relogio,
        SorteioDoEnvio sorteio,
        MetricasDoEnvio metricas,
        ControleDeVazao vazao,
        ILogger<EnviadorDeEventos> log)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(metricas);
        _buffer = buffer;
        _cliente = cliente;
        _opcoes = opcoes;
        _relogio = relogio;
        _sorteio = sorteio;
        _metricas = metricas;
        _vazao = vazao;
        _log = log;
        _estados = Enum.GetValues<Destino>().ToDictionary(d => d, _ => new EstadoDoDestino());
        metricas.ObservarTamanho(() => Enum.GetValues<Destino>()
            .Select(d => new Measurement<long>(_vazao.Tamanho(d), new KeyValuePair<string, object?>("destino", d.Texto()))));
    }

    public SituacaoDoDestino Situacao(Destino destino)
    {
        if (string.IsNullOrEmpty(_opcoes.Destinos.De(destino).Url))
        {
            return SituacaoDoDestino.SemUrl;
        }

        var estado = _estados[destino];
        lock (estado)
        {
            return estado.Situacao == SituacaoDoDestino.Esperando && estado.Ate <= _relogio.GetUtcNow()
                ? SituacaoDoDestino.Ativo
                : estado.Situacao;
        }
    }

    /// <summary>
    /// Uma volta do laço de um destino. Devolve verdadeiro quando enviou um lote, para o laço seguir sem
    /// esperar. Os testes chamam este método direto, com o relógio falso.
    /// </summary>
    public async Task<bool> ProcessarUmaVezAsync(Destino destino, CancellationToken cancellationToken)
    {
        var agora = _relogio.GetUtcNow();
        await DesistirDosVencidosAsync(destino, agora, cancellationToken).ConfigureAwait(false);
        _vazao.Atualizar(destino, await _buffer.TamanhoAsync(destino, cancellationToken).ConfigureAwait(false));

        if (string.IsNullOrEmpty(_opcoes.Destinos.De(destino).Url) || !Pronto(destino, agora))
        {
            return false;
        }

        var lote = await _buffer.ReservarLoteAsync(destino, _opcoes.LimitesDoLote, _opcoes.Lote.MaxEspera, agora, cancellationToken).ConfigureAwait(false);
        if (lote.Count == 0)
        {
            return false;
        }

        await ProcessarLoteAsync(destino, lote, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Quando a próxima volta faz sentido: logo, ou quando a espera do destino vence.</summary>
    internal TimeSpan Intervalo(Destino destino)
    {
        var basico = TimeSpan.FromTicks(Math.Clamp(_opcoes.Lote.MaxEspera.Ticks / 5, TimeSpan.FromMilliseconds(10).Ticks, TimeSpan.FromSeconds(1).Ticks));
        var estado = _estados[destino];
        lock (estado)
        {
            var restante = estado.Ate - _relogio.GetUtcNow();
            return estado.Situacao != SituacaoDoDestino.Ativo && restante > basico ? TimeSpan.FromTicks(Math.Min(restante.Ticks, TimeSpan.FromSeconds(1).Ticks)) : basico;
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enum.GetValues<Destino>().Select(d => LacoAsync(d, stoppingToken)));

    private async Task LacoAsync(Destino destino, CancellationToken cancelamento)
    {
        while (!cancelamento.IsCancellationRequested)
        {
            try
            {
                if (await ProcessarUmaVezAsync(destino, cancelamento).ConfigureAwait(false))
                {
                    continue;
                }

                await Task.Delay(Intervalo(destino), _relogio, cancelamento).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // O laço nunca para por uma falha do buffer ou do ingestor.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                FalhaNoLaco(_log, destino, erro);
                await Task.Delay(TimeSpan.FromSeconds(1), _relogio, cancelamento).ConfigureAwait(false);
            }
        }
    }

    private bool Pronto(Destino destino, DateTimeOffset agora)
    {
        var estado = _estados[destino];
        lock (estado)
        {
            return estado.Situacao == SituacaoDoDestino.Ativo || estado.Ate <= agora;
        }
    }

    private async Task DesistirDosVencidosAsync(Destino destino, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var vencidos = await _buffer.VencidosAsync(destino, agora, cancellationToken).ConfigureAwait(false);
        if (vencidos.Count == 0)
        {
            return;
        }

        await _buffer.DescartarAsync(destino, vencidos, MotivoDeDescarte.EnvioFalhou, null, agora, cancellationToken).ConfigureAwait(false);
        _metricas.Descartados(destino, MotivoDeDescarte.EnvioFalhou, vencidos.Count);
        var paginacoes = string.Join(", ", vencidos.Select(v => v.CorrelationId).OfType<string>().Distinct(StringComparer.Ordinal));
        LogDoEnvio.Desistencia(_log, vencidos.Count, destino, paginacoes.Length == 0 ? "nenhuma" : paginacoes);
    }

    private async Task ProcessarLoteAsync(Destino destino, IReadOnlyList<EventoNoBuffer> lote, CancellationToken cancellationToken)
    {
        var resposta = await _cliente.EnviarAsync(destino, lote[0].EventType, lote, cancellationToken).ConfigureAwait(false);
        var agora = _relogio.GetUtcNow();
        var classificacao = LeituraDaResposta.Classificar(resposta, lote.Count);
        _metricas.Tentativa(destino, resposta.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "rede");
        switch (classificacao)
        {
            case ClassificacaoDaResposta.AceitoInteiro:
                await AceitarAsync(destino, lote, agora, cancellationToken).ConfigureAwait(false);
                break;
            case ClassificacaoDaResposta.AceiteParcial parcial:
                var recusadas = parcial.Recusados.ToDictionary(r => r.Index, r => r.Reason);
                await AceitarAsync(destino, [.. lote.Where((_, i) => !recusadas.ContainsKey(i))], agora, cancellationToken).ConfigureAwait(false);
                foreach (var (indice, motivo) in recusadas)
                {
                    await DescartarAsync(destino, [lote[indice]], MotivoDeDescarte.RecusadoIngestor, motivo, agora, cancellationToken).ConfigureAwait(false);
                }

                break;
            case ClassificacaoDaResposta.LoteInvalido:
                Ativar(destino);
                await DescartarAsync(destino, lote, MotivoDeDescarte.LoteInvalido, "400 sem a lista de recusados", agora, cancellationToken).ConfigureAwait(false);
                break;
            case ClassificacaoDaResposta.Credencial:
                var proximoTeste = agora + _opcoes.Repeticao.TesteDeCredencial;
                Esperar(destino, SituacaoDoDestino.Pausado401, proximoTeste, zerarFalhas: false);
                await _buffer.DevolverAsync(destino, lote, proximoTeste, cancellationToken).ConfigureAwait(false);
                LogDoEnvio.CredencialRecusada(_log, destino, proximoTeste);
                break;
            case ClassificacaoDaResposta.Dividir:
                await DividirAsync(destino, lote, agora, cancellationToken).ConfigureAwait(false);
                break;
            case ClassificacaoDaResposta.Repetir repetir:
                await RepetirAsync(destino, lote, repetir, resposta, agora, cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private async Task DividirAsync(Destino destino, IReadOnlyList<EventoNoBuffer> lote, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        if (DivisaoDoLote.Dividir(lote) is not { } partes)
        {
            await DescartarAsync(destino, lote, MotivoDeDescarte.EventoGrandeDemais, "413 com um evento sozinho", agora, cancellationToken).ConfigureAwait(false);
            return;
        }

        await ProcessarLoteAsync(destino, partes.Primeira, cancellationToken).ConfigureAwait(false);
        await ProcessarLoteAsync(destino, partes.Segunda, cancellationToken).ConfigureAwait(false);
    }

    private async Task RepetirAsync(
        Destino destino, IReadOnlyList<EventoNoBuffer> lote, ClassificacaoDaResposta.Repetir repetir, RespostaHttp resposta, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var estado = _estados[destino];
        int falhas;
        lock (estado)
        {
            falhas = ++estado.FalhasSeguidas;
        }

        var espera = PoliticaDeRepeticao.Espera(falhas, _opcoes.Repeticao.Base, _opcoes.Repeticao.Teto, _sorteio.Proximo(), repetir.RetryAfter);
        var proxima = agora + espera;
        Esperar(destino, SituacaoDoDestino.Esperando, proxima, zerarFalhas: false);
        await _buffer.DevolverAsync(destino, lote, proxima, cancellationToken).ConfigureAwait(false);
        if (repetir.Erro is { } erro)
        {
            LogDoEnvio.RespostaNaoEsperada(_log, destino, erro, proxima);
        }
        else
        {
            LogDoEnvio.Repeticao(_log, destino, resposta.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "rede", proxima);
        }
    }

    private async Task AceitarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> aceitos, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        Ativar(destino);
        if (aceitos.Count == 0)
        {
            return;
        }

        await _buffer.ConfirmarAsync(destino, aceitos, agora, cancellationToken).ConfigureAwait(false);
        _metricas.Aceitos(destino, aceitos[0].EventType, aceitos.Count);
        foreach (var item in aceitos)
        {
            _metricas.Atraso(destino, agora - item.ProducedAt);
        }
    }

    private async Task DescartarAsync(
        Destino destino, IReadOnlyList<EventoNoBuffer> itens, MotivoDeDescarte motivo, string? motivoDoIngestor, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await _buffer.DescartarAsync(destino, itens, motivo, motivoDoIngestor, agora, cancellationToken).ConfigureAwait(false);
        _metricas.Descartados(destino, motivo, itens.Count);
        LogDoEnvio.Descarte(_log, itens.Count, destino, motivo.Texto(), motivoDoIngestor);
    }

    private void Ativar(Destino destino)
    {
        var estado = _estados[destino];
        lock (estado)
        {
            estado.Situacao = SituacaoDoDestino.Ativo;
            estado.FalhasSeguidas = 0;
        }
    }

    private void Esperar(Destino destino, SituacaoDoDestino situacao, DateTimeOffset ate, bool zerarFalhas)
    {
        var estado = _estados[destino];
        lock (estado)
        {
            estado.Situacao = situacao;
            estado.Ate = ate;
            if (zerarFalhas)
            {
                estado.FalhasSeguidas = 0;
            }
        }
    }

    [LoggerMessage(EventId = 2009, EventName = "Envio.FalhaNoLaco", Level = LogLevel.Error, Message = "Falha no laço de envio de {Destino}. O laço continua")]
    private static partial void FalhaNoLaco(ILogger logger, Destino destino, Exception erro);

    private sealed class EstadoDoDestino
    {
        public SituacaoDoDestino Situacao { get; set; } = SituacaoDoDestino.Ativo;

        public DateTimeOffset Ate { get; set; }

        public int FalhasSeguidas { get; set; }
    }
}
