namespace OpenFinance.Coletor.Coleta.Operacao;

/// <summary>Um pedido da operação recusado inteiro, com os motivos (sem usuário, sem motivo, configuração inválida).</summary>
public sealed class PedidoInvalidoException : Exception
{
    public PedidoInvalidoException(IReadOnlyList<string> motivos)
        : base(string.Join(" ", motivos ?? throw new ArgumentNullException(nameof(motivos))))
    {
        Motivos = motivos;
    }

    public PedidoInvalidoException()
        : this(["pedido inválido."])
    {
    }

    public PedidoInvalidoException(string message)
        : this([message])
    {
    }

    public PedidoInvalidoException(string message, Exception innerException)
        : base(message, innerException)
    {
        Motivos = [message];
    }

    public IReadOnlyList<string> Motivos { get; }
}

/// <summary>Quais fluxos a operação quer ver ou reativar. Sem estado, os dois que param: quarentena e bloqueado.</summary>
public sealed record FiltroDeFluxos(string? Transmissora = null, string? Familia = null, string? Estado = null, IReadOnlyList<string>? Ids = null);

/// <summary>Um fluxo como a operação o vê: estado, motivo e falhas, sem dado de cliente.</summary>
public sealed record FluxoDaOperacao(
    string Id,
    string Transmissora,
    string ConsentId,
    string Familia,
    string Fluxo,
    string Estado,
    string? Motivo,
    int FalhasSeguidas,
    string? UltimoCodigoDeErro,
    string? UltimoDesfecho,
    string? ResourceId = null);

/// <summary>Os fluxos para a operação: listar e reativar com gravação condicional ao estado (FR-011, FR-015).</summary>
public interface IFluxosDaOperacao
{
    Task<IReadOnlyList<FluxoDaOperacao>> ListarAsync(FiltroDeFluxos filtro, int teto, CancellationToken cancellationToken);

    /// <summary>Reativa se o fluxo ainda estiver em <paramref name="estadoEsperado"/>: zera as falhas e vence agora.</summary>
    Task<bool> ReativarAsync(string id, string estadoEsperado, string estadoNovo, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>O estado do consentimento na transmissora, por <c>GET /consents/{consentId}</c> pelo proxy (RN55).</summary>
public interface IConsentimentoNaTransmissora
{
    /// <summary>O <c>data.status</c>, ou nulo sem resposta válida.</summary>
    Task<string?> EstadoAsync(string consentId, string transmissora, CancellationToken cancellationToken);
}

/// <summary>Um registro da auditoria: o que a operação mudou, sem documento, conta ou token (RN84).</summary>
public sealed record RegistroDeAuditoria(
    string FluxoId,
    string Acao,
    string Usuario,
    string Motivo,
    IReadOnlyDictionary<string, object?> Antes,
    IReadOnlyDictionary<string, object?> Depois,
    DateTimeOffset Em,
    string CorrelationId,
    string? Perfil = null,
    string? Aprovador = null,
    string? PropostaId = null);

public interface IAuditoria
{
    Task GravarAsync(RegistroDeAuditoria registro, CancellationToken cancellationToken);
}

/// <summary>Um pedido de reativação (UC08). O usuário e o motivo são obrigatórios.</summary>
public sealed record PedidoDeReativacao(
    FiltroDeFluxos Filtro,
    string? Usuario,
    string? Motivo,
    string CorrelationId,
    string? Perfil = null,
    string? Aprovador = null,
    string? PropostaId = null);

/// <summary>O resultado da reativação de um fluxo.</summary>
public sealed record ResultadoDaReativacao(string FluxoId, string Resultado);

/// <summary>Os resultados possíveis de cada fluxo na reativação (FR-014).</summary>
public static class ResultadosDaReativacao
{
    public const string Reativado = "reativado";
    public const string NaoReativavel = "nao_reativavel";
    public const string ConsentimentoRevogado = "consentimento_revogado";
    public const string ConsentimentoNaoAutorizado = "consentimento_nao_autorizado";
    public const string SemResposta = "sem_resposta";

    /// <summary>O <c>fluxoId</c> pedido pela API não existe (spec 008).</summary>
    public const string NaoEncontrado = "nao_encontrado";
}

/// <summary>A reativação de fluxos em quarentena ou bloqueados (UC08, RN55). A API da spec 008 usa a mesma.</summary>
public interface IReativacaoDeFluxos
{
    Task<IReadOnlyList<ResultadoDaReativacao>> ReativarAsync(PedidoDeReativacao pedido, CancellationToken cancellationToken);
}
