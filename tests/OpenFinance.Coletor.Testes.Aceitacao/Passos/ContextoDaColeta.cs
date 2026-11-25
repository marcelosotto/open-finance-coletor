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

    internal CancellationTokenSource? Parar { get; set; }

    internal Task? Ciclo { get; set; }

    internal OpenFinance.Coletor.Coleta.Agendamento.Supervisor? Supervisor { get; set; }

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
        if (Parar is not null)
        {
            await Parar.CancelAsync();
            if (Ciclo is not null)
            {
                await Ciclo;
            }

            if (Supervisor is not null)
            {
                await Supervisor.StopAsync(CancellationToken.None);
                Supervisor.Dispose();
            }

            Parar.Dispose();
        }

        _cliente?.Dispose();
        _ambiente?.Dispose();
        if (_lista is not null)
        {
            await _lista.DisposeAsync();
        }
    }
}

/// <summary>Libera o contexto da coleta no fim do cenário.</summary>
[Binding]
public sealed class GanchosDaColeta(ContextoDaColeta contexto)
{
    [AfterScenario]
    public async Task Encerrar() => await contexto.DisposeAsync();
}
