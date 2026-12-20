namespace RatioMaster.Services;

/// <summary>
/// Lets only one process per Windows session run the application. A second process signals the first
/// one (so it can bring its window forward) and is expected to exit.
/// </summary>
public sealed partial class SingleInstanceGuard : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _signal;
    private readonly RegisteredWaitHandle? _registration;

    public SingleInstanceGuard(string name)
    {
        _mutex = new Mutex(true, $@"Local\{name}.Instance", out var created);
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Activate");
        IsFirstInstance = created;

        if (created)
        {
            _registration = ThreadPool.RegisterWaitForSingleObject(
                _signal,
                (_, _) => ActivationRequested?.Invoke(),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    public bool IsFirstInstance { get; }

    /// <summary>Raised on a thread-pool thread when another process asked this one to show itself.</summary>
    public event Action? ActivationRequested;

    public void SignalFirstInstance() => _signal.Set();

    public void Dispose()
    {
        _registration?.Unregister(null);
        _signal.Dispose();
        _mutex.Dispose();
    }
}
