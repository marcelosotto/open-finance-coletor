using System.Text.Json;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Consentimentos;

/// <summary>
/// Um evento lido do tópico. <see cref="Evento"/> é nulo quando a mensagem nem é JSON. <see cref="Concluir"/>
/// guarda a posição de leitura: só é chamado depois da gravação (FR-001).
/// </summary>
public sealed record EventoRecebido(JsonElement? Evento, Func<ValueTask> Concluir);

/// <summary>Os eventos de consentimento (FR-008). A implementação real lê o Kafka.</summary>
public interface IFonteDeEventosDeConsentimento
{
    IAsyncEnumerable<EventoRecebido> LerAsync(CancellationToken cancellationToken);
}

/// <summary>A lista falhou no meio, ou veio fora do contrato. A rodada não conta como sucesso (FR-006).</summary>
public sealed class FalhaDaListaException : Exception
{
    public FalhaDaListaException()
    {
    }

    public FalhaDaListaException(string message)
        : base(message)
    {
    }

    public FalhaDaListaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A lista paginada do sistema de consentimentos (FR-005, FR-008).</summary>
public interface IListaDeConsentimentos
{
    /// <summary>
    /// Página por página, seguindo o <c>links.next</c>. Sem <paramref name="atualizadoDesde"/>, a lista inteira.
    /// Uma falha no meio lança <see cref="FalhaDaListaException"/>.
    /// </summary>
    IAsyncEnumerable<IReadOnlyList<JsonElement>> LerAsync(DateTimeOffset? atualizadoDesde, CancellationToken cancellationToken);
}

/// <summary>O resultado de gravar uma versão (FR-003).</summary>
public enum ResultadoDaGravacao
{
    Gravado,
    SemMudanca,
    ForaDoContrato,
}

/// <summary>A base de consentimentos do Coletor.</summary>
public interface IBaseDeConsentimentos
{
    /// <summary>Grava se a versão for mais nova que a gravada, numa só operação condicional.</summary>
    Task<ResultadoDaGravacao> GravarAsync(Consentimento consentimento, DateTimeOffset gravadoEm, CancellationToken cancellationToken);

    /// <summary>Marca os consentimentos que apareceram numa leitura da lista.</summary>
    Task MarcarConferidosAsync(IReadOnlyCollection<string> consentIds, DateTimeOffset conferidoEm, CancellationToken cancellationToken);

    /// <summary>Os <c>AUTHORISED</c> gravados antes de <paramref name="inicio"/> que não apareceram na lista desde então.</summary>
    Task<IReadOnlyList<string>> AtivosNaoConferidosDesdeAsync(DateTimeOffset inicio, CancellationToken cancellationToken);

    Task<bool> VaziaAsync(CancellationToken cancellationToken);

    /// <summary>O consentimento gravado, ou nulo.</summary>
    Task<Consentimento?> ObterAsync(string consentId, CancellationToken cancellationToken);

    /// <summary>Guarda o último resultado da API de Recursos aplicado ao consentimento (FR-011).</summary>
    Task GravarRecursosAsync(string consentId, IReadOnlyList<RecursoDaApi> recursos, CancellationToken cancellationToken);

    /// <summary>
    /// Um lote de consentimentos com recursos da família, em ordem de <c>consentId</c>, depois de
    /// <paramref name="depoisDe"/>. Serve para ligar um fluxo sobre os recursos já conhecidos (FR-012).
    /// </summary>
    Task<IReadOnlyList<(Consentimento Consentimento, IReadOnlyList<RecursoDaApi> Recursos)>> ComRecursosDaFamiliaAsync(
        IReadOnlyCollection<string> tipos, string? depoisDe, int limite, CancellationToken cancellationToken);

    /// <summary>Quantos consentimentos há em cada estado (FR-022).</summary>
    Task<IReadOnlyDictionary<string, long>> ContarPorEstadoAsync(CancellationToken cancellationToken);

    /// <summary>Se algum consentimento tem o pseudônimo de uma versão da chave diferente da ativa (FR-007).</summary>
    Task<bool> HaPseudonimoDeOutraVersaoAsync(string versaoAtiva, CancellationToken cancellationToken);
}

/// <summary>As contagens de uma rodada da conferência.</summary>
public sealed record ContagemDaConferencia(int Paginas, int Lidos, int Gravados, int Invalidos, int Ausentes);

/// <summary>Uma rodada da conferência como a Saúde mostra (RN81): o tipo, quando correu, como acabou e o motivo da falha.</summary>
public sealed record RodadaDaConferencia(
    string Tipo,
    DateTimeOffset Inicio,
    DateTimeOffset? Fim,
    string Resultado,
    int Lidos,
    int Gravados,
    string? Falha);

/// <summary>O registro das rodadas da conferência, na coleção <c>conferencias</c> (research R8).</summary>
public interface IRegistroDeConferencias
{
    Task<string> IniciarAsync(DecisaoDaConferencia decisao, string instancia, DateTimeOffset inicio, CancellationToken cancellationToken);

    /// <summary>Fecha a rodada; <paramref name="falha"/> é o motivo curto quando não deu certo, sem dado de cliente.</summary>
    Task ConcluirAsync(string id, bool sucesso, ContagemDaConferencia contagem, string? falha, DateTimeOffset fim, CancellationToken cancellationToken);

    /// <summary>O início da última rodada com sucesso, e o da última lista inteira com sucesso.</summary>
    Task<(DateTimeOffset? Ultima, DateTimeOffset? UltimaInteira)> SituacaoAsync(CancellationToken cancellationToken);

    /// <summary>A última rodada que terminou, com sucesso ou não; nula se nenhuma terminou ainda.</summary>
    Task<RodadaDaConferencia?> UltimaTerminadaAsync(CancellationToken cancellationToken);
}

/// <summary>Travas com lease, para uma tarefa rodar numa só instância (research R8).</summary>
public interface ITravas
{
    /// <summary>O número da posse, ou nulo se outra instância tem a trava válida.</summary>
    Task<long?> TentarPegarAsync(string nome, string dono, DateTimeOffset agora, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>Falso se a trava não é mais deste dono com este número.</summary>
    Task<bool> RenovarAsync(string nome, string dono, long numero, DateTimeOffset ate, CancellationToken cancellationToken);

    Task SoltarAsync(string nome, string dono, long numero, CancellationToken cancellationToken);

    /// <summary>Pede a leitura da lista inteira, depois da troca da versão ativa da chave (FR-007).</summary>
    Task PedirListaInteiraAsync(DateTimeOffset em, string versaoDaChave, CancellationToken cancellationToken);

    Task<bool> HaPedidoDeListaInteiraAsync(CancellationToken cancellationToken);

    /// <summary>Remove o pedido feito até <paramref name="ate"/>: um pedido posterior continua valendo.</summary>
    Task AtenderPedidoDeListaInteiraAsync(DateTimeOffset ate, CancellationToken cancellationToken);
}
