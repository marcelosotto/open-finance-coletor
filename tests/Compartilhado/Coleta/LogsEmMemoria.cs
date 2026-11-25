using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace OpenFinance.Coletor.Testes.Compartilhado.Coleta;

/// <summary>Guarda as mensagens de log, com as exceções, para os testes de privacidade procurarem valores em claro.</summary>
internal sealed class LogsEmMemoria : ILoggerFactory, ILoggerProvider
{
    private readonly ConcurrentQueue<string> _linhas = new();

    public IReadOnlyCollection<string> Linhas => [.. _linhas];

    public string Tudo => string.Join('\n', _linhas);

    public ILogger CreateLogger(string categoryName) => new Registrador(this, categoryName);

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public void Dispose()
    {
    }

    private sealed class Registrador(LogsEmMemoria logs, string categoria) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            logs._linhas.Enqueue($"{logLevel} {categoria} {eventId.Name}: {formatter(state, exception)} {exception}");
    }
}
