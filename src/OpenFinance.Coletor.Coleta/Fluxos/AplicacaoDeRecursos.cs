using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Fluxos;

/// <summary>
/// Aplica o resultado da API de Recursos a um consentimento (FR-011). A execução do fluxo <c>recursos</c> (spec 005)
/// chama este passo. Grava os recursos, garante um fluxo por recurso e fluxo ligado, e tira da fila o recurso que
/// sumiu. Nada é apagado.
/// </summary>
public sealed class AplicacaoDeRecursos(
    IBaseDeConsentimentos baseDeConsentimentos,
    IRepositorioDeFluxos fluxos,
    IConfiguracaoDeFluxosAtual configuracao,
    TimeProvider relogio)
{
    /// <summary>Devolve quantos fluxos o plano pediu, ou -1 se o consentimento não está na base.</summary>
    public async Task<int> AplicarAsync(string consentId, IReadOnlyList<RecursoDaApi> recursos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recursos);
        if (await baseDeConsentimentos.ObterAsync(consentId, cancellationToken).ConfigureAwait(false) is not { } consentimento)
        {
            return -1;
        }

        await baseDeConsentimentos.GravarRecursosAsync(consentId, recursos, cancellationToken).ConfigureAwait(false);
        var plano = PlanoDeFluxos.Calcular(consentimento, recursos, configuracao.Atual);
        var agora = relogio.GetUtcNow();
        await fluxos.GarantirAsync(plano, agora, cancellationToken).ConfigureAwait(false);
        var presentes = new List<string>(recursos.Count);
        for (var i = 0; i < recursos.Count; i++)
        {
            presentes.Add(recursos[i].ResourceId);
        }

        await fluxos.MarcarRecursosAusentesAsync(consentId, presentes, cancellationToken).ConfigureAwait(false);
        return plano.Count;
    }
}
