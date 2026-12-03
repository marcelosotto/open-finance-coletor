using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Operacao;

/// <summary>Uma página de uma lista, com a chave do último item quando há mais (research R8).</summary>
public sealed record Pagina<T>(IReadOnlyList<T> Itens, string? ProximaChave);

/// <summary>Um pseudônimo com a versão da chave que o gerou (RN77).</summary>
public sealed record HashComVersao(string Hash, string Versao);

/// <summary>Um critério da consulta de consentimentos: só um dos três (UC16).</summary>
public sealed record CriterioDaConsulta(IReadOnlyList<HashComVersao>? Documentos, IReadOnlyList<HashComVersao>? Contas, string? ConsentId);

public sealed record RejeicaoConsultada(string? RejectedBy, string? Code);

public sealed record RecursoConsultado(string ResourceId, string Type, string Status);

public sealed record FluxoConsultado(
    string FluxoId,
    string Transmissora,
    string ConsentId,
    string? ResourceId,
    string Familia,
    string Fluxo,
    string Estado,
    string? DataCoberta,
    DateTimeOffset? UltimaColetaEm,
    string? UltimoDesfecho,
    string? UltimoCodigoDeErro,
    int FalhasSeguidas,
    DateTimeOffset? ProximoVencimento,
    int AtrasoMinutos,
    string? Motivo = null,
    string? Periodicidade = null,
    string? UltimoCorrelationId = null,
    DateTimeOffset? UltimaFalhaEm = null)
{
    /// <summary>
    /// Quantas falhas seguidas faltam para a quarentena (RN51) no fluxo ativo cujo último desfecho conta falha; nulo nos
    /// outros, porque eles não andam para a quarentena.
    /// </summary>
    public int? FaltamParaQuarentena =>
        Estado == EstadosDoFluxo.Ativo && UltimoDesfecho is { } desfecho && OpenFinance.Coletor.Dominio.Coleta.PoliticaDeDesfecho.ContaFalha(desfecho)
            ? Math.Max(0, OpenFinance.Coletor.Dominio.Coleta.PoliticaDeDesfecho.FalhasParaQuarentena - FalhasSeguidas)
            : null;
}

public sealed record ConsentimentoConsultado(
    string ConsentId,
    string OrganisationId,
    string NomeDaTransmissora,
    string Status,
    IReadOnlyList<string> Permissions,
    DateTimeOffset? AtualizadoEm,
    RejeicaoConsultada? Rejection,
    IReadOnlyList<RecursoConsultado> Recursos,
    IReadOnlyList<FluxoConsultado> Fluxos);

/// <summary>A consulta de consentimentos pelo pseudônimo, pela conta ou pelo <c>consentId</c> (UC16, RN88).</summary>
public interface IConsultaDeConsentimentos
{
    Task<Pagina<ConsentimentoConsultado>> ConsultarAsync(CriterioDaConsulta criterio, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Uma transmissora cadastrada: só o nome e se está ativa (UC17, ADR-010).</summary>
public sealed record Transmissora(string OrganisationId, string Nome, bool Ativa, long Versao, DateTimeOffset AtualizadoEm);

/// <summary>O <c>organisationId</c> já está cadastrado (409).</summary>
public sealed class TransmissoraRepetidaException : Exception
{
    public TransmissoraRepetidaException()
        : base("a transmissora já está cadastrada.")
    {
    }

    public TransmissoraRepetidaException(string message)
        : base(message)
    {
    }

    public TransmissoraRepetidaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A versão lida da transmissora não é mais a atual (412).</summary>
public sealed class TransmissoraDesatualizadaException : Exception
{
    public TransmissoraDesatualizadaException()
        : base("a transmissora mudou depois da leitura: leia a versão atual e mande de novo.")
    {
    }

    public TransmissoraDesatualizadaException(string message)
        : base(message)
    {
    }

    public TransmissoraDesatualizadaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>O cadastro das transmissoras, com versão e histórico (UC17).</summary>
public interface ITransmissoras
{
    Task<Pagina<Transmissora>> ListarAsync(int limite, string? depoisDe, CancellationToken cancellationToken);

    Task<Transmissora?> ObterAsync(string organisationId, CancellationToken cancellationToken);

    /// <summary><see cref="TransmissoraRepetidaException"/> se já existe.</summary>
    Task<Transmissora> CadastrarAsync(string organisationId, string nome, bool ativa, Autoria autoria, CancellationToken cancellationToken);

    /// <summary>Nulo se não existe; <see cref="TransmissoraDesatualizadaException"/> se a versão lida não é a atual.</summary>
    Task<Transmissora?> MudarAsync(string organisationId, long versaoLida, string? nome, bool? ativa, Autoria autoria, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> DesligadasAsync(CancellationToken cancellationToken);
}

/// <summary>Uma mudança no histórico da configuração ou das transmissoras (RN84).</summary>
public sealed record RegistroDoHistorico(
    string Id,
    string Secao,
    string Chave,
    long Versao,
    string Acao,
    string Usuario,
    string? Perfil,
    string Motivo,
    string? Aprovador,
    string? PropostaId,
    string? CorrelationId,
    string? AntesJson,
    string DepoisJson,
    DateTimeOffset Em);

public interface IHistoricoDaConfiguracao
{
    /// <summary>Da mais nova para a mais antiga; com <paramref name="secao"/>, só ela.</summary>
    Task<Pagina<RegistroDoHistorico>> ListarAsync(string? secao, int limite, string? depoisDe, CancellationToken cancellationToken);
}

/// <summary>Um registro da auditoria como a API o lê.</summary>
public sealed record RegistroLido(
    string Id,
    string FluxoId,
    string Acao,
    string Usuario,
    string? Perfil,
    string Motivo,
    string? Aprovador,
    string? PropostaId,
    string? CorrelationId,
    string AntesJson,
    string DepoisJson,
    DateTimeOffset Em);

public interface ILeituraDaAuditoria
{
    /// <summary>Do mais novo para o mais antigo.</summary>
    Task<Pagina<RegistroLido>> ListarAsync(string fluxoId, int limite, string? depoisDe, CancellationToken cancellationToken);
}

/// <summary>
/// Os filtros e a ordem da lista de fluxos. Os filtros somam: <paramref name="Atrasados"/> é só ativo com vencimento
/// passado, e <paramref name="ConsentId"/> e <paramref name="ResourceId"/> são por igualdade.
/// </summary>
public sealed record PedidoDaListaDeFluxos(
    string? Estado = null,
    string? Transmissora = null,
    string? Familia = null,
    bool Atrasados = false,
    string? ConsentId = null,
    string? ResourceId = null,
    bool PelaProximaColeta = false,
    string? Fluxo = null,
    string? Desfecho = null,
    string? Codigo = null,
    bool ComFalha = false,
    bool PelaUltimaFalha = false);

/// <summary>Um fluxo e a última falha guardada nele (RN96).</summary>
public sealed record FluxoComUltimaFalha(FluxoConsultado Fluxo, OpenFinance.Coletor.Dominio.Coleta.UltimaFalha? UltimaFalha);

/// <summary>A leitura da última falha de um fluxo pelo id (RN96).</summary>
public interface ILeituraDaUltimaFalha
{
    /// <summary>Nulo se o fluxo não existe.</summary>
    Task<FluxoComUltimaFalha?> ObterAsync(string fluxoId, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Os fluxos para a API: a lista paginada em qualquer estado e o resumo por transmissora (UC17, C-06, RN94).</summary>
public interface IListaDeFluxos
{
    /// <summary>
    /// Sem estado, os fluxos em todos os estados. Por <c>fluxoId</c>, ou pela próxima coleta com
    /// <see cref="PedidoDaListaDeFluxos.PelaProximaColeta"/>; aí <paramref name="depoisDe"/> é a chave de uma
    /// <see cref="OpenFinance.Coletor.Dominio.Fluxos.PosicaoNaAgenda"/>.
    /// </summary>
    Task<Pagina<FluxoConsultado>> ListarAsync(PedidoDaListaDeFluxos pedido, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Os números dos fluxos por transmissora e por família, lidos na hora.</summary>
    Task<ResumoDosFluxos> ResumirAsync(DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Os alertas para a API, do mais novo para o mais antigo, com cursor (C-10).</summary>
public interface IAlertasPaginados
{
    Task<Pagina<OpenFinance.Coletor.Coleta.Saude.Alerta>> ListarAsync(string? estado, string? nivel, int limite, string? depoisDe, CancellationToken cancellationToken);
}

/// <summary>Diz se um erro é o banco fora do ar, para a API responder 503 sem conhecer o driver do banco.</summary>
public interface IClassificadorDeFalhas
{
    bool BancoIndisponivel(Exception erro);
}

/// <summary>O recurso de um fluxo na base de transações: a chave dos registros guardados de uma coleta.</summary>
public sealed record RecursoNaBase(string Transmissora, string Familia, string Fluxo, string ResourceId);

/// <summary>Um registro guardado, como veio no item de <c>data[]</c>, com a página de onde saiu.</summary>
public sealed record RegistroGuardado(int Pagina, string RegistroJson);

/// <summary>
/// A última coleta de um recurso guardada na base de transações: o <c>correlationId</c> e a data dela, o total de
/// registros e os primeiros pela página. Sem registro, tudo nulo e zero; com a base desligada, <see cref="Desligada"/>.
/// </summary>
public sealed record UltimaColetaGuardada(bool Desligada, string? CorrelationId, DateTimeOffset? ColetadoEm, long Total, IReadOnlyList<RegistroGuardado> Registros)
{
    public static UltimaColetaGuardada SemRegistro { get; } = new(false, null, null, 0, []);

    public static UltimaColetaGuardada BaseDesligada { get; } = new(true, null, null, 0, []);
}

/// <summary>
/// A leitura da base de transações para o back-office: o payload da última coleta de um recurso (RN47a, ADR-004). Nunca
/// devolve o pseudônimo do cliente.
/// </summary>
public interface ILeituraDaBaseDeTransacoes
{
    /// <summary>A coleta com o maior <c>coletadoEm</c> do recurso; os registros dela pela página, até <paramref name="limite"/>.</summary>
    Task<UltimaColetaGuardada> UltimaColetaAsync(RecursoNaBase recurso, int limite, CancellationToken cancellationToken);
}
