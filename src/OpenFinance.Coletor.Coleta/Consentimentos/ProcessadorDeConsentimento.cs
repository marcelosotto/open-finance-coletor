using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Coleta.Consentimentos;

/// <summary>Liga o domínio ao componente de pseudônimo, o único que lê a chave (princípio VI).</summary>
public sealed class PseudonimizacaoDoComponente(Pseudonimizador pseudonimizador) : IPseudonimizacao
{
    public PseudonimoCalculado? Documento(string? documento) =>
        pseudonimizador.Documento(documento) is { } p ? new PseudonimoCalculado(p.Hash, p.Versao) : null;

    public PseudonimoCalculado? Conta(string? compeCode, string? branchCode, string? number, string? checkDigit) =>
        pseudonimizador.Conta(compeCode, branchCode, number, checkDigit) is { } p ? new PseudonimoCalculado(p.Hash, p.Versao) : null;
}

/// <summary>O que aconteceu com uma versão.</summary>
public enum ResultadoDoProcessamento
{
    Gravado,
    SemMudanca,
    Invalido,
}

/// <summary>
/// Lê, grava e leva aos fluxos uma versão de consentimento, venha ela do evento ou da lista. O mesmo caminho
/// serve aos dois (research R12). O log traz só o <c>consentId</c> e o motivo, nunca o objeto.
/// </summary>
public sealed partial class ProcessadorDeConsentimento(
    IPseudonimizacao pseudonimizacao,
    IBaseDeConsentimentos baseDeConsentimentos,
    IRepositorioDeFluxos fluxos,
    IConfiguracaoDeFluxosAtual configuracao,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger<ProcessadorDeConsentimento> log)
{
    public const string OrigemEvento = "evento";
    public const string OrigemLista = "lista";

    /// <summary>Um evento do tópico, com o envelope.</summary>
    public Task<(ResultadoDoProcessamento Resultado, string? ConsentId)> ProcessarEventoAsync(JsonElement? evento, CancellationToken cancellationToken) =>
        evento is { } json
            ? ProcessarAsync(LeituraDoConsentimento.LerEvento(json, pseudonimizacao), OrigemEvento, cancellationToken)
            : ProcessarAsync(ResultadoDaLeitura.Invalido("json"), OrigemEvento, cancellationToken);

    /// <summary>Um item da lista, sem envelope.</summary>
    public Task<(ResultadoDoProcessamento Resultado, string? ConsentId)> ProcessarItemAsync(JsonElement item, CancellationToken cancellationToken) =>
        ProcessarAsync(LeituraDoConsentimento.LerObjeto(item, pseudonimizacao), OrigemLista, cancellationToken);

    private async Task<(ResultadoDoProcessamento, string?)> ProcessarAsync(ResultadoDaLeitura leitura, string origem, CancellationToken cancellationToken)
    {
        if (leitura.Consentimento is not { } consentimento)
        {
            Descartar(origem, null, leitura.Detalhe ?? "objeto");
            return (ResultadoDoProcessamento.Invalido, null);
        }

        var agora = relogio.GetUtcNow();
        var gravacao = await baseDeConsentimentos.GravarAsync(consentimento, agora, cancellationToken).ConfigureAwait(false);
        switch (gravacao)
        {
            case ResultadoDaGravacao.ForaDoContrato:
                Descartar(origem, consentimento.ConsentId, "estado_depois_de_rejected");
                return (ResultadoDoProcessamento.Invalido, consentimento.ConsentId);
            case ResultadoDaGravacao.SemMudanca:
                metricas.VersaoLida("sem_mudanca", origem);
                return (ResultadoDoProcessamento.SemMudanca, consentimento.ConsentId);
            default:
                await fluxos.AtualizarConsentimentoAsync(consentimento, agora, cancellationToken).ConfigureAwait(false);

                // O consentimento AUTHORISED ganha o fluxo recursos, já vencido (FR-010).
                await fluxos.GarantirAsync(PlanoDeFluxos.Calcular(consentimento, null, configuracao.Atual), agora, cancellationToken).ConfigureAwait(false);
                metricas.VersaoLida("gravado", origem);
                VersaoGravada(log, consentimento.ConsentId, consentimento.Estado, origem);
                return (ResultadoDoProcessamento.Gravado, consentimento.ConsentId);
        }
    }

    private void Descartar(string origem, string? consentId, string campo)
    {
        metricas.VersaoLida(ResultadoDaLeitura.EventoInvalido, origem);
        VersaoDescartada(log, consentId ?? "?", campo, origem);
    }

    [LoggerMessage(EventId = 4001, EventName = "Consentimentos.VersaoGravada", Level = LogLevel.Debug, Message = "Consentimento {ConsentId} gravado em {Estado}, pelo {Origem}")]
    private static partial void VersaoGravada(ILogger logger, string consentId, string estado, string origem);

    [LoggerMessage(EventId = 4002, EventName = "Consentimentos.EventoInvalido", Level = LogLevel.Warning, Message = "Versão de consentimento descartada (evento_invalido): consentimento {ConsentId}, campo {Campo}, pelo {Origem}")]
    private static partial void VersaoDescartada(ILogger logger, string consentId, string campo, string origem);
}
