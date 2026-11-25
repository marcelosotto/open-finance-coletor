using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Fluxos;

/// <summary>Os fluxos da coleta ativa, um documento por recurso × fluxo (research R4).</summary>
public interface IRepositorioDeFluxos
{
    /// <summary>Cria os que faltam e atualiza a disponibilidade dos que existem. Nunca duplica (FR-014).</summary>
    Task GarantirAsync(IReadOnlyCollection<FluxoDesejado> fluxos, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>
    /// Leva aos fluxos a versão nova do consentimento: autorizado, expiração e, em <c>REJECTED</c> ou vencido, o
    /// bloqueio com o motivo (FR-013). Devolve quantos fluxos mudaram.
    /// </summary>
    Task<long> AtualizarConsentimentoAsync(Consentimento consentimento, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Bloqueia com <c>consentimento_vencido</c> os fluxos com <c>expiraEm</c> até <paramref name="ate"/> (FR-013).</summary>
    Task<long> BloquearVencidosAsync(DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>Tira da fila os fluxos de recurso do consentimento cujo recurso sumiu da API de Recursos (FR-011).</summary>
    Task<long> MarcarRecursosAusentesAsync(string consentId, IReadOnlyCollection<string> presentes, CancellationToken cancellationToken);

    /// <summary>Passa a <c>desligado</c> os fluxos <c>ativo</c> do fluxo, sem apagar (FR-012).</summary>
    Task<long> DesligarAsync(string familia, string fluxo, CancellationToken cancellationToken);

    /// <summary>Volta a <c>ativo</c> os fluxos <c>desligado</c> do fluxo. Um <c>bloqueado</c> continua bloqueado.</summary>
    Task<long> LigarAsync(string familia, string fluxo, CancellationToken cancellationToken);

    /// <summary>Muda a periodicidade; vale no próximo vencimento de cada fluxo.</summary>
    Task<long> AtualizarPeriodicidadeAsync(string familia, string fluxo, string periodicidade, CancellationToken cancellationToken);

    /// <summary>Os fluxos ligados cuja criação já percorreu os recursos conhecidos, como <c>familia:fluxo</c>.</summary>
    Task<IReadOnlySet<string>> LigadosAplicadosAsync(CancellationToken cancellationToken);

    Task GravarLigadosAplicadosAsync(IReadOnlyCollection<string> ligados, CancellationToken cancellationToken);

    /// <summary>
    /// Pega até <paramref name="teto"/> fluxos elegíveis da transmissora, cada um numa operação atômica, e grava o
    /// lease desta instância com um número novo (FR-016, research R5).
    /// </summary>
    Task<IReadOnlyList<FluxoPego>> PegarAsync(string transmissora, int teto, string dono, DateTimeOffset agora, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>Renova os leases. Devolve os fluxos cuja posse se perdeu (FR-017).</summary>
    Task<IReadOnlyCollection<string>> RenovarAsync(IReadOnlyCollection<FluxoPego> fluxos, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>
    /// Grava o resultado só se o lease ainda é desta instância com o mesmo número; libera o lease e marca o próximo
    /// vencimento. Nunca muda o estado (FR-013, FR-018, FR-019). Falso quando a gravação é recusada.
    /// </summary>
    Task<bool> GravarResultadoAsync(FluxoPego fluxo, ResultadoDaExecucao resultado, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Quantos fluxos estão na fila e vencidos em cada transmissora (FR-022).</summary>
    Task<IReadOnlyDictionary<string, long>> VencidosPorTransmissoraAsync(DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>As transmissoras com algum fluxo ativo (FR-015).</summary>
    Task<IReadOnlyList<string>> TransmissorasComFluxoAsync(CancellationToken cancellationToken);
}

/// <summary>A configuração de fluxos em vigor, relida sem reiniciar (FR-012, RNF12).</summary>
public interface IConfiguracaoDeFluxosAtual
{
    ConfiguracaoDeFluxos Atual { get; }
}

/// <summary>Uma configuração que só muda quando alguém a troca: para testes e para o padrão.</summary>
public sealed class ConfiguracaoDeFluxosFixa(ConfiguracaoDeFluxos inicial) : IConfiguracaoDeFluxosAtual
{
    private ConfiguracaoDeFluxos _atual = inicial;

    public ConfiguracaoDeFluxos Atual
    {
        get => Volatile.Read(ref _atual);
        set => Volatile.Write(ref _atual, value ?? throw new ArgumentNullException(nameof(value)));
    }
}
