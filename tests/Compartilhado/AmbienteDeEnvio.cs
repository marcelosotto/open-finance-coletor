using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Infra.Envio;
using OpenFinance.Coletor.IngestorFalso;

namespace OpenFinance.Coletor.Testes.Compartilhado;

/// <summary>
/// Os dois ingestores falsos em processo e o envio ligado a eles, com o relógio falso. O enviador não
/// roda sozinho: o teste chama <see cref="ProcessarAsync"/>, que dá as voltas e avança o relógio. Assim
/// os 15 minutos do prazo passam em milissegundos.
/// </summary>
internal sealed class AmbienteDeEnvio : IAsyncDisposable
{
    private readonly ServiceProvider _servicos;

    private AmbienteDeEnvio(IngestorEmExecucao mqd, IngestorEmExecucao pcm, ServiceProvider servicos, FakeTimeProvider relogio, RegistroDeLogs logs)
    {
        Mqd = mqd;
        Pcm = pcm;
        _servicos = servicos;
        Relogio = relogio;
        Logs = logs;
    }

    public IngestorEmExecucao Mqd { get; }

    public IngestorEmExecucao Pcm { get; }

    public FakeTimeProvider Relogio { get; }

    public RegistroDeLogs Logs { get; }

    public IEnvioDeEventos Envio => _servicos.GetRequiredService<IEnvioDeEventos>();

    public EnviadorDeEventos Enviador => _servicos.GetRequiredService<EnviadorDeEventos>();

    public IBufferDeEnvio Buffer => _servicos.GetRequiredService<IBufferDeEnvio>();

    public OpcoesDoEnvio Opcoes => _servicos.GetRequiredService<OpcoesDoEnvio>();

    public IServiceProvider Servicos => _servicos;

    public EstadoDoFalso FalsoDe(Destino destino) => destino == Destino.ValidadorMqd ? Mqd.Estado : Pcm.Estado;

    public static async Task<AmbienteDeEnvio> CriarAsync(
        Action<OpcoesDoEnvio>? ajustar = null, string? conexaoDoMongo = null, string versaoDoMqd = VersaoDoContrato.Atual, IMeterFactory? medidores = null, string? bancoDoMongo = null)
    {
        var mqd = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd", Versao = versaoDoMqd });
        var pcm = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm" });
        var opcoes = new OpcoesDoEnvio
        {
            Ambiente = Exemplos.Ambiente,
            Destinos = new OpcoesDosDestinos
            {
                ValidadorMqd = new OpcoesDoDestino { Url = mqd.Endereco.ToString() },
                ValidadorPcm = new OpcoesDoDestino { Url = pcm.Endereco.ToString() },
            },
        };
        ajustar?.Invoke(opcoes);

        var relogio = new FakeTimeProvider(Exemplos.Instante);
        var logs = new RegistroDeLogs();
        var servicos = new ServiceCollection();
        servicos.AddLogging(l => l.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
        servicos.AddSingleton<TimeProvider>(relogio);
        servicos.AddSingleton(new SorteioDoEnvio(new Random(7).NextDouble));
        if (medidores is not null)
        {
            servicos.AddSingleton(medidores);
        }

        servicos.AdicionarEnvioDeEventos(opcoes);
        if (conexaoDoMongo is not null)
        {
            servicos.AddSingleton<IMongoClient>(new MongoClient(conexaoDoMongo));
            servicos.AddSingleton(new OpcoesDoBufferDuravel { Banco = bancoDoMongo ?? "envio_" + Guid.NewGuid().ToString("N")[..12] });
            servicos.UsarBufferDeEnvio<BufferDuravelMongo>();
            servicos.AddSingleton<IRegistroDeAceites, RegistroDeAceites>();
            servicos.AddSingleton<IAvisosDeDesistencia, AvisosDeDesistencia>();
        }

        return new AmbienteDeEnvio(mqd, pcm, servicos.BuildServiceProvider(), relogio, logs);
    }

    /// <summary>
    /// Dá voltas no enviador do destino até não haver mais o que fazer agora, avançando o relógio em
    /// <paramref name="passo"/> entre as voltas, por no máximo <paramref name="duracao"/> de relógio falso.
    /// </summary>
    public async Task ProcessarAsync(Destino destino, TimeSpan duracao, TimeSpan? passo = null)
    {
        var fim = Relogio.GetUtcNow() + duracao;
        var intervalo = passo ?? TimeSpan.FromSeconds(1);
        var limiteReal = DateTime.UtcNow.AddSeconds(30);
        while (Relogio.GetUtcNow() < fim)
        {
            if (DateTime.UtcNow > limiteReal)
            {
                throw new TimeoutException("o enviador não terminou em 30 s de relógio real.");
            }

            if (!await Enviador.ProcessarUmaVezAsync(destino, CancellationToken.None))
            {
                Relogio.Advance(intervalo);
            }
        }
    }

    /// <summary>Uma volta só, sem mexer no relógio.</summary>
    public Task<bool> UmaVoltaAsync(Destino destino) => Enviador.ProcessarUmaVezAsync(destino, CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        await _servicos.DisposeAsync();
        await Mqd.DisposeAsync();
        await Pcm.DisposeAsync();
    }
}

/// <summary>Guarda o nome do evento de log, o nível e a mensagem.</summary>
internal sealed class RegistroDeLogs : ILoggerProvider
{
    private readonly List<(string Evento, LogLevel Nivel, string Mensagem)> _registros = [];

    public IReadOnlyList<(string Evento, LogLevel Nivel, string Mensagem)> Registros
    {
        get
        {
            lock (_registros)
            {
                return [.. _registros];
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new Registrador(this);

    public void Dispose()
    {
    }

    private sealed class Registrador(RegistroDeLogs dono) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (dono._registros)
            {
                dono._registros.Add((eventId.Name ?? string.Empty, logLevel, formatter(state, exception)));
            }
        }
    }
}
