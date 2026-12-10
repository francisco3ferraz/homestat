using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Homestat.Api.Tests.Harness;

public sealed record LogEntry(string Category, LogLevel Level, string Message);

public sealed class LogRecorder : ILoggerProvider
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyCollection<LogEntry> Entries => _entries;

    public Task<LogEntry> WaitForAsync(Func<LogEntry, bool> match, string what) =>
        Eventually.Get(() => Task.FromResult(_entries.FirstOrDefault(match)), what);

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _entries);

    public void Dispose() { }

    private sealed class Logger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception)));
    }
}
