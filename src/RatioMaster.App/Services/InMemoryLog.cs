using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;

namespace RatioMaster.Services;

public sealed record LogEntry(DateTime Time, LogLevel Level, string Category, string Message)
{
    public string TimeText => Time.ToString("HH:mm:ss");

    public string Source => Category.StartsWith("RatioMaster.", StringComparison.Ordinal) ? string.Empty : Category;

    public string LevelText => Level switch
    {
        LogLevel.Warning => "WARN",
        LogLevel.Error or LogLevel.Critical => "ERROR",
        LogLevel.Debug or LogLevel.Trace => "DEBUG",
        _ => "INFO",
    };

    public override string ToString() => $"{Time:yyyy-MM-dd HH:mm:ss} [{LevelText}] {Message}";
}

public sealed class InMemoryLogStore
{
    private const int Capacity = 2000;
    private readonly DispatcherQueue _dispatcher;

    public InMemoryLogStore(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public void Add(LogEntry entry)
    {
        if (!_dispatcher.TryEnqueue(() => Append(entry)))
        {
            Append(entry);
        }
    }

    public void Clear() => _dispatcher.TryEnqueue(Entries.Clear);

    private void Append(LogEntry entry)
    {
        Entries.Add(entry);
        while (Entries.Count > Capacity)
        {
            Entries.RemoveAt(0);
        }
    }
}

public sealed class InMemoryLoggerProvider(InMemoryLogStore store) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new StoreLogger(store, categoryName);

    public void Dispose()
    {
    }

    private sealed class StoreLogger(InMemoryLogStore store, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (exception is not null)
            {
                message += " " + exception.Message;
            }

            store.Add(new LogEntry(DateTime.Now, logLevel, category, message));
        }
    }
}
