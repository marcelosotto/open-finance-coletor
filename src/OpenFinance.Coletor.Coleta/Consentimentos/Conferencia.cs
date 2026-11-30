using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Consentimentos;

namespace OpenFinance.Coletor.Coleta.Consentimentos;

/// <summary>
/// A conferência da base com a lista do sistema de consentimentos (FR-005 a FR-007, RN18a). Uma só instância roda
/// por vez, pela trava. De hora em hora, só o que mudou; uma vez por dia, na base vazia e depois da troca da chave,
/// a lista inteira. Só o estado que veio da fonte revoga: um ausente da lista inteira é contado e alertado.
/// </summary>
public sealed partial class Conferencia(
    IListaDeConsentimentos lista,
    IBaseDeConsentimentos baseDeConsentimentos,
    IRegistroDeConferencias registro,
    ITravas travas,
    IRepositorioDeFluxos fluxos,
    ProcessadorDeConsentimento processador,
    OpcoesDosConsentimentos opcoes,
    IdentidadeDaInstancia instancia,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger<Conferencia> log) : BackgroundService
{
    public const string NomeDaTrava = "conferencia-de-consentimentos";

    /// <summary>Quantos ausentes vão para o log com o <c>consentId</c>; o total vai sempre na métrica.</summary>
    public const int AusentesNoLog = 100;

    private readonly RegrasDaConferencia _regras = opcoes.Conferencia.Regras();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RodarSeDevidaAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Uma falha da agenda não derruba o processo: alerta e olha de novo no ciclo seguinte.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                AgendaFalhou(log, erro.GetType().Name, erro);
            }

            try
            {
                await Task.Delay(opcoes.Conferencia.Verificacao, relogio, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Pega a trava e roda o que a agenda mandar. Devolve a decisão tomada, ou nula se outra instância tem a trava.
    /// </summary>
    public async Task<DecisaoDaConferencia?> RodarSeDevidaAsync(CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var lease = opcoes.Conferencia.Lease;
        if (await travas.TentarPegarAsync(NomeDaTrava, instancia.Nome, agora, agora + lease, cancellationToken).ConfigureAwait(false) is not { } numero)
        {
            return null;
        }

        try
        {
            var (ultima, ultimaInteira) = await registro.SituacaoAsync(cancellationToken).ConfigureAwait(false);
            var situacao = new SituacaoDaConferencia
            {
                BaseVazia = await baseDeConsentimentos.VaziaAsync(cancellationToken).ConfigureAwait(false),
                PedidoDeListaInteira = await travas.HaPedidoDeListaInteiraAsync(cancellationToken).ConfigureAwait(false),
                UltimaComSucesso = ultima,
                UltimaInteiraComSucesso = ultimaInteira,
            };
            var decisao = AgendaDaConferencia.Decidir(agora, situacao, _regras);
            if (decisao.Tipo != TipoDeConferencia.Nenhuma)
            {
                await RodarAsync(decisao, numero, cancellationToken).ConfigureAwait(false);
            }

            return decisao;
        }
        finally
        {
            await travas.SoltarAsync(NomeDaTrava, instancia.Nome, numero, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task RodarAsync(DecisaoDaConferencia decisao, long numero, CancellationToken cancellationToken)
    {
        var inicio = relogio.GetUtcNow();
        var tipo = decisao.Tipo == TipoDeConferencia.Inteira ? "inteira" : "mudancas";
        var id = await registro.IniciarAsync(decisao, instancia.Nome, inicio, cancellationToken).ConfigureAwait(false);
        using var posse = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var renovacao = RenovarAsync(numero, posse);
        int paginas = 0, lidos = 0, gravados = 0, invalidos = 0, ausentes = 0;
        var sucesso = false;
        string? falha = null;
        try
        {
            await foreach (var pagina in lista.LerAsync(decisao.AtualizadoDesde, posse.Token).ConfigureAwait(false))
            {
                paginas++;
                var vistos = new List<string>(pagina.Count);
                for (var i = 0; i < pagina.Count; i++)
                {
                    lidos++;
                    var (resultado, consentId) = await processador.ProcessarItemAsync(pagina[i], posse.Token).ConfigureAwait(false);
                    gravados += resultado == ResultadoDoProcessamento.Gravado ? 1 : 0;
                    invalidos += resultado == ResultadoDoProcessamento.Invalido ? 1 : 0;
                    if (consentId is not null)
                    {
                        vistos.Add(consentId);
                    }
                }

                await baseDeConsentimentos.MarcarConferidosAsync(vistos, inicio, posse.Token).ConfigureAwait(false);
            }

            if (decisao.Tipo == TipoDeConferencia.Inteira)
            {
                ausentes = await ContarAusentesAsync(inicio, posse.Token).ConfigureAwait(false);
                await travas.AtenderPedidoDeListaInteiraAsync(inicio, posse.Token).ConfigureAwait(false);
            }

            var vencidos = await fluxos.BloquearVencidosAsync(inicio, posse.Token).ConfigureAwait(false);
            sucesso = true;
            RodadaTerminada(log, tipo, decisao.Motivo ?? "?", paginas, lidos, gravados, invalidos, ausentes, vencidos);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // A lista que falhou no meio não bloqueia nada: conta, alerta e a rodada não vale (FR-006).
        catch (Exception erro)
#pragma warning restore CA1031
        {
            RodadaFalhou(log, tipo, paginas, erro.GetType().Name, erro);
            falha = MotivoDaFalha(erro);
        }
        finally
        {
            await posse.CancelAsync().ConfigureAwait(false);
            await renovacao.ConfigureAwait(false);
            var fim = relogio.GetUtcNow();
            metricas.ConferenciaTerminada(tipo, fim - inicio, sucesso);
            await registro.ConcluirAsync(id, sucesso, new ContagemDaConferencia(paginas, lidos, gravados, invalidos, ausentes), falha, fim, CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// O motivo que a Saúde mostra. A falha da lista tem texto próprio, sem dado de cliente; das outras fica só o tipo,
    /// porque a mensagem pode trazer o que veio do item (RN88).
    /// </summary>
    internal static string MotivoDaFalha(Exception erro) => erro is FalhaDaListaException ? erro.Message : erro.GetType().Name;

    private async Task<int> ContarAusentesAsync(DateTimeOffset inicio, CancellationToken cancellationToken)
    {
        var ausentes = await baseDeConsentimentos.AtivosNaoConferidosDesdeAsync(inicio, cancellationToken).ConfigureAwait(false);
        if (ausentes.Count == 0)
        {
            return 0;
        }

        metricas.Ausentes(ausentes.Count);
        for (var i = 0; i < ausentes.Count && i < AusentesNoLog; i++)
        {
            Ausente(log, ausentes[i]);
        }

        AusentesNaLista(log, ausentes.Count);
        return ausentes.Count;
    }

    /// <summary>Renova a trava a cada um terço do lease. Se a posse se perde, cancela a rodada.</summary>
    private async Task RenovarAsync(long numero, CancellationTokenSource posse)
    {
        var lease = opcoes.Conferencia.Lease;
        try
        {
            while (true)
            {
                await Task.Delay(lease / 3, relogio, posse.Token).ConfigureAwait(false);
                var renovada = await travas.RenovarAsync(NomeDaTrava, instancia.Nome, numero, relogio.GetUtcNow() + lease, posse.Token).ConfigureAwait(false);
                if (!renovada)
                {
                    PossePerdida(log);
                    await posse.CancelAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // A rodada terminou.
        }
    }

    [LoggerMessage(EventId = 4020, EventName = "Conferencia.Terminada", Level = LogLevel.Information, Message = "Conferência {Tipo} ({Motivo}) terminou: {Paginas} páginas, {Lidos} lidos, {Gravados} gravados, {Invalidos} inválidos, {Ausentes} ausentes, {Vencidos} fluxos vencidos bloqueados")]
    private static partial void RodadaTerminada(ILogger logger, string tipo, string motivo, int paginas, int lidos, int gravados, int invalidos, int ausentes, long vencidos);

    [LoggerMessage(EventId = 4021, EventName = "Conferencia.Falhou", Level = LogLevel.Error, Message = "Conferência {Tipo} falhou depois de {Paginas} páginas ({Erro}). Nada foi bloqueado por ausência, e a próxima rodada repete o intervalo")]
    private static partial void RodadaFalhou(ILogger logger, string tipo, int paginas, string erro, Exception excecao);

    [LoggerMessage(EventId = 4022, EventName = "Conferencia.Ausente", Level = LogLevel.Warning, Message = "Consentimento {ConsentId} ativo no Coletor e ausente da lista inteira. Os fluxos seguem; confira na fonte")]
    private static partial void Ausente(ILogger logger, string consentId);

    [LoggerMessage(EventId = 4023, EventName = "Conferencia.Ausentes", Level = LogLevel.Warning, Message = "{Quantidade} consentimentos ativos ausentes da lista inteira")]
    private static partial void AusentesNaLista(ILogger logger, int quantidade);

    [LoggerMessage(EventId = 4024, EventName = "Conferencia.PossePerdida", Level = LogLevel.Warning, Message = "A trava da conferência foi perdida; a rodada para")]
    private static partial void PossePerdida(ILogger logger);

    [LoggerMessage(EventId = 4025, EventName = "Conferencia.AgendaFalhou", Level = LogLevel.Error, Message = "A agenda da conferência falhou ({Tipo})")]
    private static partial void AgendaFalhou(ILogger logger, string tipo, Exception erro);
}
