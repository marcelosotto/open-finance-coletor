using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Operacao;

/// <summary>
/// Reativa fluxos em quarentena ou bloqueados (UC08, RN55, RN84): exige usuário e motivo, confere o consentimento do
/// bloqueado na base e na transmissora, grava condicionalmente ao estado e audita cada fluxo reativado.
/// </summary>
public sealed partial class ReativacaoDeFluxos(
    IFluxosDaOperacao fluxos,
    IBaseDeConsentimentos consentimentos,
    IConsentimentoNaTransmissora transmissora,
    IAuditoria auditoria,
    IConfiguracaoDeFluxosAtual configuracao,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger<ReativacaoDeFluxos> log) : IReativacaoDeFluxos
{
    /// <summary>O máximo de fluxos de um pedido.</summary>
    public const int Teto = 10_000;

    public async Task<IReadOnlyList<ResultadoDaReativacao>> ReativarAsync(PedidoDeReativacao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var faltando = new List<string>();
        if (string.IsNullOrWhiteSpace(pedido.Usuario))
        {
            faltando.Add("o usuário é obrigatório.");
        }

        if (string.IsNullOrWhiteSpace(pedido.Motivo))
        {
            faltando.Add("o motivo é obrigatório.");
        }

        if (faltando.Count > 0)
        {
            metricas.Reativacao("pedido_recusado");
            throw new PedidoInvalidoException(faltando);
        }

        var encontrados = await fluxos.ListarAsync(pedido.Filtro, Teto, cancellationToken).ConfigureAwait(false);
        var resultados = new List<ResultadoDaReativacao>(encontrados.Count);
        for (var i = 0; i < encontrados.Count; i++)
        {
            var resultado = await ReativarAsync(encontrados[i], pedido, cancellationToken).ConfigureAwait(false);
            metricas.Reativacao(resultado);
            resultados.Add(new ResultadoDaReativacao(encontrados[i].Id, resultado));
        }

        return resultados;
    }

    private async Task<string> ReativarAsync(FluxoDaOperacao fluxo, PedidoDeReativacao pedido, CancellationToken cancellationToken)
    {
        if (fluxo.Estado is not (EstadosDoFluxo.EmQuarentena or EstadosDoFluxo.Bloqueado))
        {
            return ResultadosDaReativacao.NaoReativavel;
        }

        if (fluxo.Estado == EstadosDoFluxo.Bloqueado)
        {
            var local = await consentimentos.ObterAsync(fluxo.ConsentId, cancellationToken).ConfigureAwait(false);
            if (local is null || local.Estado == EstadosDoConsentimento.Rejeitado)
            {
                return ResultadosDaReativacao.ConsentimentoRevogado;
            }

            var remoto = await transmissora.EstadoAsync(fluxo.ConsentId, fluxo.Transmissora, cancellationToken).ConfigureAwait(false);
            if (remoto is null)
            {
                return ResultadosDaReativacao.SemResposta;
            }

            if (remoto != EstadosDoConsentimento.Autorizado)
            {
                return ResultadosDaReativacao.ConsentimentoNaoAutorizado;
            }
        }

        var ligado = fluxo.Familia == Familias.Recursos || configuracao.Atual.Ligado(fluxo.Familia, fluxo.Fluxo) is not null;
        var novo = ligado ? EstadosDoFluxo.Ativo : EstadosDoFluxo.Desligado;
        var agora = relogio.GetUtcNow();
        if (!await fluxos.ReativarAsync(fluxo.Id, fluxo.Estado, novo, agora, cancellationToken).ConfigureAwait(false))
        {
            // Outra reativação chegou antes: o fluxo já não está no estado lido.
            return ResultadosDaReativacao.NaoReativavel;
        }

        await auditoria.GravarAsync(
            new RegistroDeAuditoria(
                fluxo.Id,
                "reativar",
                pedido.Usuario!,
                pedido.Motivo!,
                new Dictionary<string, object?> { ["estado"] = fluxo.Estado, ["motivo"] = fluxo.Motivo, ["falhasSeguidas"] = fluxo.FalhasSeguidas },
                new Dictionary<string, object?> { ["estado"] = novo, ["motivo"] = ligado ? null : MotivosDoFluxo.FluxoDesligado, ["falhasSeguidas"] = 0 },
                agora,
                pedido.CorrelationId,
                pedido.Perfil,
                pedido.Aprovador,
                pedido.PropostaId),
            cancellationToken).ConfigureAwait(false);
        Reativado(log, fluxo.Id, fluxo.Estado, novo, pedido.Usuario!);
        return ResultadosDaReativacao.Reativado;
    }

    [LoggerMessage(EventId = 4080, EventName = "Fluxos.Reativado", Level = LogLevel.Information, Message = "Fluxo {Fluxo} reativado de {Antes} para {Depois} por {Usuario} (RN55)")]
    private static partial void Reativado(ILogger logger, string fluxo, string antes, string depois, string usuario);
}
