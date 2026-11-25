using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>
/// Estado de um cenário de <c>agendamento-e-lease.feature</c>: um banco novo no MongoDB do Testcontainers, a lista
/// falsa e o relógio falso. O transporte do Kafka é coberto pelos testes de integração; aqui o evento entra pelo
/// mesmo processador que o consumo usa.
/// </summary>
public sealed class ContextoDaColeta : IAsyncDisposable
{
    private AmbienteDaColeta? _ambiente;
    private ListaFalsa? _lista;
    private HttpClient? _cliente;

    internal LogsEmMemoria Logs { get; } = new();

    internal AmbienteDaColeta Ambiente => _ambiente ?? throw new InvalidOperationException("o cenário não montou a coleta.");

    internal ListaFalsa Lista => _lista ?? throw new InvalidOperationException("o cenário não montou a lista.");

    internal async Task MontarAsync()
    {
        if (_ambiente is not null)
        {
            return;
        }

        _lista = await ListaFalsa.IniciarAsync();
        _ambiente = new AmbienteDaColeta(await MongoDaAceitacao.ConexaoAsync(), _lista.Endereco, Logs);
        _cliente = new HttpClient();
        await Indices.CriarAsync(_ambiente.Banco, CancellationToken.None);
    }

    internal Task<OpenFinance.Coletor.Dominio.Consentimentos.DecisaoDaConferencia?> RodarConferenciaAsync() =>
        Ambiente.Conferencia(_cliente!).RodarSeDevidaAsync(CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        _cliente?.Dispose();
        _ambiente?.Dispose();
        if (_lista is not null)
        {
            await _lista.DisposeAsync();
        }
    }
}

/// <summary>Libera o contexto da coleta no fim do cenário e marca os cenários das histórias ainda não entregues.</summary>
[Binding]
public sealed class GanchosDaColeta(ContextoDaColeta contexto, ScenarioContext cenario, Reqnroll.UnitTestProvider.IUnitTestRuntimeProvider testes)
{
    /// <summary>
    /// Os cenários das histórias seguintes desta spec, com a tarefa que os liga. Aparecem como ignorados, com o
    /// motivo, e saem daqui quando a história entra: não somem em silêncio.
    /// </summary>
    private static readonly Dictionary<string, string> Pendentes = new(StringComparer.Ordinal)
    {
        ["Só recurso disponível de consentimento autorizado é coletado"] = "US3 (T043)",
        ["Dados Cadastrais não vêm da API de Recursos"] = "US3 (T043)",
        ["Incluir um fluxo é configuração"] = "US3 (T043)",
        ["Dois workers não coletam o mesmo fluxo"] = "US4 (T051)",
        ["O lease é renovado enquanto o worker trabalha"] = "US4 (T051)",
        ["Worker que cai devolve o fluxo"] = "US4 (T051)",
        ["Uma transmissora lenta não segura as outras"] = "US5 (T056)",
        ["Fluxo fora de ação sai da fila"] = "US5 (T056)",
    };

    [BeforeScenario(Order = 0)]
    public void PularHistoriaPendente()
    {
        if (Pendentes.TryGetValue(cenario.ScenarioInfo.Title, out var historia))
        {
            testes.TestIgnore($"Pendente nesta spec: entra com a {historia} da spec 004.");
        }
    }

    [AfterScenario]
    public async Task Encerrar() => await contexto.DisposeAsync();
}
