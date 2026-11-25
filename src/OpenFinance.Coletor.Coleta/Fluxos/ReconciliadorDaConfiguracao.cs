using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Fluxos;

/// <summary>
/// Leva a configuração de fluxos aos fluxos, a cada 30 s e sem reiniciar (FR-012, RNF12, research R10). Desligar
/// tira da fila sem apagar; ligar volta os desligados e cria, em lotes, os fluxos dos recursos já conhecidos; a
/// periodicidade nova vale no próximo vencimento. Uma só instância reconcilia por vez.
/// </summary>
public sealed partial class ReconciliadorDaConfiguracao(
    IConfiguracaoDeFluxosAtual configuracao,
    IRepositorioDeFluxos fluxos,
    IBaseDeConsentimentos baseDeConsentimentos,
    ITravas travas,
    IdentidadeDaInstancia instancia,
    TimeProvider relogio,
    ILogger<ReconciliadorDaConfiguracao> log) : BackgroundService
{
    public const string NomeDaTrava = "reconciliacao-de-fluxos";
    public const int TamanhoDoLote = 1000;
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>Reconcilia uma vez. Devolve falso se outra instância tem a trava.</summary>
    public async Task<bool> ReconciliarAsync(CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        if (await travas.TentarPegarAsync(NomeDaTrava, instancia.Nome, agora, agora + Lease, cancellationToken).ConfigureAwait(false) is not { } numero)
        {
            return false;
        }

        using var posse = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var renovacao = RenovarAsync(numero, posse);
        try
        {
            await AplicarAsync(configuracao.Atual, posse.Token).ConfigureAwait(false);
            return true;
        }
        finally
        {
            await posse.CancelAsync().ConfigureAwait(false);
            await renovacao.ConfigureAwait(false);
            await travas.SoltarAsync(NomeDaTrava, instancia.Nome, numero, CancellationToken.None).ConfigureAwait(false);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReconciliarAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Uma falha da reconciliação não derruba o processo: alerta e tenta no ciclo seguinte.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                ReconciliacaoFalhou(log, erro.GetType().Name, erro);
            }

            try
            {
                await Task.Delay(Intervalo, relogio, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task AplicarAsync(ConfiguracaoDeFluxos atual, CancellationToken cancellationToken)
    {
        var ligados = new List<FluxoLigado>();
        for (var i = 0; i < Familias.Tabela.Count; i++)
        {
            var daTabela = Familias.Tabela[i];
            if (atual.Ligado(daTabela.Familia, daTabela.Fluxo) is { } ligado)
            {
                ligados.Add(ligado);
                await fluxos.LigarAsync(ligado.Familia, ligado.Fluxo, cancellationToken).ConfigureAwait(false);
                await fluxos.AtualizarPeriodicidadeAsync(ligado.Familia, ligado.Fluxo, ligado.Periodicidade, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await fluxos.DesligarAsync(daTabela.Familia, daTabela.Fluxo, cancellationToken).ConfigureAwait(false);
            }
        }

        await fluxos.AtualizarPeriodicidadeAsync(Familias.Recursos, Familias.Recursos, atual.PeriodicidadeDeRecursos, cancellationToken).ConfigureAwait(false);

        var aplicados = await fluxos.LigadosAplicadosAsync(cancellationToken).ConfigureAwait(false);
        for (var i = 0; i < ligados.Count; i++)
        {
            if (!aplicados.Contains(ligados[i].Chave))
            {
                var criados = await CriarParaRecursosConhecidosAsync(ligados[i], cancellationToken).ConfigureAwait(false);
                FluxoLigado(log, ligados[i].Chave, criados);
            }
        }

        await fluxos.GravarLigadosAplicadosAsync(ligados.ConvertAll(l => l.Chave), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Percorre, em lotes, os consentimentos com recursos da família e garante os fluxos do fluxo ligado.</summary>
    private async Task<int> CriarParaRecursosConhecidosAsync(FluxoLigado ligado, CancellationToken cancellationToken)
    {
        var soEste = new ConfiguracaoDeFluxos { Ligados = [ligado] };
        var tipos = Familias.TiposDa(ligado.Familia);
        string? depoisDe = null;
        var criados = 0;
        while (true)
        {
            var lote = await baseDeConsentimentos.ComRecursosDaFamiliaAsync(tipos, depoisDe, TamanhoDoLote, cancellationToken).ConfigureAwait(false);
            if (lote.Count == 0)
            {
                return criados;
            }

            var desejados = new List<FluxoDesejado>();
            for (var i = 0; i < lote.Count; i++)
            {
                var plano = PlanoDeFluxos.Calcular(lote[i].Consentimento, lote[i].Recursos, soEste);
                for (var j = 0; j < plano.Count; j++)
                {
                    if (plano[j].Familia != Familias.Recursos)
                    {
                        desejados.Add(plano[j]);
                    }
                }
            }

            await fluxos.GarantirAsync(desejados, relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            criados += desejados.Count;
            depoisDe = lote[^1].Consentimento.ConsentId;
        }
    }

    private async Task RenovarAsync(long numero, CancellationTokenSource posse)
    {
        try
        {
            while (true)
            {
                await Task.Delay(Lease / 3, relogio, posse.Token).ConfigureAwait(false);
                if (!await travas.RenovarAsync(NomeDaTrava, instancia.Nome, numero, relogio.GetUtcNow() + Lease, posse.Token).ConfigureAwait(false))
                {
                    await posse.CancelAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // A reconciliação terminou.
        }
    }

    [LoggerMessage(EventId = 4050, EventName = "Fluxos.Ligado", Level = LogLevel.Information, Message = "Fluxo {Fluxo} ligado: {Quantidade} fluxos garantidos para os recursos já conhecidos")]
    private static partial void FluxoLigado(ILogger logger, string fluxo, int quantidade);

    [LoggerMessage(EventId = 4051, EventName = "Fluxos.ReconciliacaoFalhou", Level = LogLevel.Error, Message = "A reconciliação da configuração de fluxos falhou ({Tipo})")]
    private static partial void ReconciliacaoFalhou(ILogger logger, string tipo, Exception erro);
}
