using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Reqnroll;
using Testcontainers.ClickHouse;
using Testcontainers.Redis;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>O Redis e o ClickHouse dos cenários da coleta ativa, com Testcontainers. Sem Docker, o cenário falha.</summary>
internal static class ConteineresDaColeta
{
    private static readonly Lazy<Task<RedisContainer>> Redis = new(async () =>
    {
        var conteiner = new RedisBuilder("redis:7.4").Build();
        await Iniciar(conteiner.StartAsync);
        return conteiner;
    });

    private static readonly Lazy<Task<ClickHouseContainer>> ClickHouse = new(async () =>
    {
        var conteiner = new ClickHouseBuilder("clickhouse/clickhouse-server:25.8").WithUsername("coletor").WithPassword("coletor-local").Build();
        await Iniciar(conteiner.StartAsync);
        return conteiner;
    });

    public static async Task<string> RedisAsync() => (await Redis.Value).GetConnectionString();

    public static async Task<Uri> ClickHouseAsync()
    {
        var conteiner = await ClickHouse.Value;
        return new Uri($"http://{conteiner.Hostname}:{conteiner.GetMappedPublicPort(8123)}/");
    }

    private static async Task Iniciar(Func<CancellationToken, Task> iniciar)
    {
        try
        {
            await iniciar(CancellationToken.None);
        }
        catch (Exception erro)
        {
            throw new InvalidOperationException($"infraestrutura indisponível: {erro.Message}", erro);
        }
    }
}

/// <summary>Estado de um cenário da coleta ativa: o banco falso, o MongoDB, o Redis e a execução da spec 005.</summary>
public sealed class ContextoDaColetaAtiva : IAsyncDisposable
{
    private AmbienteDaColetaAtiva? _ambiente;

    internal LogsEmMemoria Logs { get; } = new();

    internal List<ResultadoDaExecucao> Resultados { get; } = [];

    internal ResultadoDaExecucao Ultimo => Resultados[^1];

    internal async Task<AmbienteDaColetaAtiva> AmbienteAsync() =>
        _ambiente ??= await AmbienteDaColetaAtiva.CriarAsync(await MongoDaAceitacao.ConexaoAsync(), await ConteineresDaColeta.RedisAsync(), Logs);

    /// <summary>Coleta o fluxo e guarda o resultado.</summary>
    internal async Task<ResultadoDaExecucao> ColetarAsync(Func<AmbienteDaColetaAtiva, FluxoPego>? fluxo = null)
    {
        var ambiente = await AmbienteAsync();
        // Por padrão, a data coberta de ontem: a rotina usa o /transactions-current, de cota 240, e o cenário pode coletar
        // mais de uma vez (o /transactions tem cota 8, e a coleta só pode usar 1 no mês).
        var resultado = await ambiente.Execucao.ExecutarAsync(
            (fluxo ?? (a => a.Transacoes(Dominio.Coleta.FusoDaColeta.Hoje(DateTimeOffset.UtcNow).AddDays(-1))))(ambiente), CancellationToken.None);
        Resultados.Add(resultado);
        return resultado;
    }

    public async ValueTask DisposeAsync()
    {
        if (_ambiente is not null)
        {
            await _ambiente.DisposeAsync();
        }
    }
}

/// <summary>Libera o contexto da coleta ativa no fim do cenário.</summary>
[Binding]
public sealed class GanchosDaColetaAtiva(ContextoDaColetaAtiva contexto)
{
    [AfterScenario]
    public async Task Encerrar() => await contexto.DisposeAsync();
}
