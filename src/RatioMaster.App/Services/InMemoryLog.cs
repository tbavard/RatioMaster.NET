using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;

namespace RatioMaster.Services;

public sealed class InMemoryLogStore
{
    private const int Capacity = 2000;
    private readonly DispatcherQueue _dispatcher;
    private readonly LogSourceColors _colors = new();

    public InMemoryLogStore(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public void Add(LogEntry entry)
    {
        var colored = entry with { ColorIndex = _colors.IndexFor(entry.Source) };
        if (!_dispatcher.TryEnqueue(() => Append(colored)))
        {
            Append(colored);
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

public sealed partial class InMemoryLoggerProvider(InMemoryLogStore store) : ILoggerProvider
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
