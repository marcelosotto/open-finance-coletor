using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Coleta.Consentimentos;

/// <summary>
/// Pede a leitura da lista inteira quando a base tem pseudônimos de uma versão da chave que não é a ativa (FR-007).
/// Pega a troca sem reiniciar e também a que chega com o processo novo. A base não guarda o documento em claro,
/// então só a fonte permite regravar os pseudônimos.
/// </summary>
public sealed partial class AvisoDaTrocaDaChave(
    IVersoesDaChave versoes,
    IBaseDeConsentimentos baseDeConsentimentos,
    ITravas travas,
    TimeProvider relogio,
    ILogger<AvisoDaTrocaDaChave> log) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(30);

    private string? _ultimaPedida;

    /// <summary>Confere uma vez. Devolve verdadeiro quando fez um pedido.</summary>
    public async Task<bool> ConferirAsync(CancellationToken cancellationToken)
    {
        var ativa = versoes.Ativa.Versao;
        if (ativa == _ultimaPedida)
        {
            return false;
        }

        if (!await baseDeConsentimentos.HaPseudonimoDeOutraVersaoAsync(ativa, cancellationToken).ConfigureAwait(false))
        {
            _ultimaPedida = ativa;
            return false;
        }

        await travas.PedirListaInteiraAsync(relogio.GetUtcNow(), ativa, cancellationToken).ConfigureAwait(false);
        _ultimaPedida = ativa;
        ListaInteiraPedida(log, ativa);
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConferirAsync(stoppingToken).ConfigureAwait(false);
                await Task.Delay(Intervalo, relogio, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A conferência da chave não derruba o processo: alerta e tenta no ciclo seguinte.
            catch (Exception erro)
#pragma warning restore CA1031
            {
                ConferenciaFalhou(log, erro.GetType().Name, erro);
                await Task.Delay(Intervalo, relogio, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(EventId = 4040, EventName = "Pseudonimo.ListaInteiraPedida", Level = LogLevel.Information, Message = "A base tem pseudônimos de outra versão da chave; pedida a lista inteira para regravar na versão {Versao}")]
    private static partial void ListaInteiraPedida(ILogger logger, string versao);

    [LoggerMessage(EventId = 4041, EventName = "Pseudonimo.ConferenciaDaChaveFalhou", Level = LogLevel.Error, Message = "A conferência da versão da chave falhou ({Tipo})")]
    private static partial void ConferenciaFalhou(ILogger logger, string tipo, Exception erro);
}
