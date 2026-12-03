using OpenFinance.Coletor.Captura.Cota;

namespace OpenFinance.Coletor.Coleta.Execucao;

/// <summary>O token do proxy: um só para todos os consentimentos, reutilizado e renovado, só em memória (RN19, Q21).</summary>
public interface ITokenDoProxy
{
    ValueTask<string> ObterAsync(CancellationToken cancellationToken);

    /// <summary>Descarta o token recusado pelo proxy; o próximo <see cref="ObterAsync"/> pede outro.</summary>
    ValueTask InvalidarAsync(string token, CancellationToken cancellationToken);
}

/// <summary>A ficha de TPM por transmissora × endpoint, no minuto cheio, compartilhada pelas instâncias (RN30 a RN32).</summary>
public interface ILimiteDeTrafego
{
    /// <summary>Espera até ter a ficha. <paramref name="tpm"/> é o TPM oficial, antes da fração.</summary>
    ValueTask PegarFichaAsync(string transmissora, string endpoint, int tpm, CancellationToken cancellationToken);

    /// <summary>Reduz o ritmo da transmissora pelo tempo configurado, depois de um 529 (RN38).</summary>
    ValueTask FrearAsync(string transmissora, CancellationToken cancellationToken);
}

/// <summary>A cota mensal compartilhada, com os tetos de 20% e 70% (RN33, RN34).</summary>
public interface ICota
{
    /// <summary>Falso quando um dos tetos não deixa reservar.</summary>
    ValueTask<bool> ReservarAsync(ChaveDaCota chave, int limiteMensal, CancellationToken cancellationToken);

    /// <summary>A primeira página respondeu 2XX: a reserva vira consumo da coleta.</summary>
    ValueTask ConfirmarAsync(ChaveDaCota chave, CancellationToken cancellationToken);

    /// <summary>Sem 2XX: a reserva é devolvida.</summary>
    ValueTask DevolverAsync(ChaveDaCota chave, CancellationToken cancellationToken);
}

/// <summary>Uma requisição ao proxy.</summary>
public sealed record RequisicaoAoProxy(string ConsentId, string CaminhoEConsulta, string Token, Guid FapiInteractionId);

/// <summary>A resposta do proxy, lida inteira com teto, ou o motivo de não ter havido resposta.</summary>
public sealed record RespostaDoProxy
{
    public required DateTimeOffset Envio { get; init; }

    public required DateTimeOffset Fim { get; init; }

    public int? Status { get; init; }

    public bool Timeout { get; init; }

    public string? FapiRecebido { get; init; }

    public ReadOnlyMemory<byte> Corpo { get; init; }

    public bool CorpoAcimaDoTeto { get; init; }

    public TimeSpan? RetryAfter { get; init; }
}

/// <summary>A chamada ao proxy do fornecedor, no formato <c>{proxy}/{consentId}/{rota}</c> (ADR-010).</summary>
public interface IClienteDoProxy
{
    Task<RespostaDoProxy> ChamarAsync(RequisicaoAoProxy requisicao, CancellationToken cancellationToken);
}

/// <summary>Uma página coletada, para a base de transações.</summary>
public sealed record PaginaColetada(
    string Transmissora,
    string Familia,
    string Fluxo,
    string ResourceId,
    string DocumentHash,
    string VersaoDaChave,
    string CorrelationId,
    int Pagina,
    DateTimeOffset ColetadoEm,
    ReadOnlyMemory<byte> Corpo);

/// <summary>
/// Uma coleta terminada, para a tabela de execuções da base de transações (RN95, RN96, ADR-012): o fluxo, o endpoint,
/// o desfecho e o código; na coleta sem sucesso, a chamada que a encerrou, quando houve uma.
/// </summary>
public sealed record ExecucaoRegistrada(
    DateTimeOffset Em,
    string FluxoId,
    string Transmissora,
    string Familia,
    string Fluxo,
    string? Endpoint,
    string ConsentId,
    string ResourceId,
    string Desfecho,
    string? Codigo,
    bool ContaFalha,
    string? CorrelationId,
    OpenFinance.Coletor.Dominio.Coleta.ChamadaQueFalhou? Chamada);

/// <summary>A base de transações, ligada por configuração (RN47).</summary>
public interface IBaseDeTransacoes
{
    bool Ligada { get; }

    /// <summary>Grava os itens de <c>data[]</c> da página. Uma falha é contada e não lança.</summary>
    Task GravarAsync(PaginaColetada pagina, CancellationToken cancellationToken);

    /// <summary>Grava uma linha na tabela de execuções (ADR-012). Uma falha é contada e não lança.</summary>
    Task GravarExecucaoAsync(ExecucaoRegistrada execucao, CancellationToken cancellationToken);
}

/// <summary>A quantidade de consentimentos ativos da instituição com uma transmissora (RN31).</summary>
public interface IQuantidadeDeConsentimentosAtivos
{
    ValueTask<long> ContarAsync(string transmissora, CancellationToken cancellationToken);
}
