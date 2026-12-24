namespace OpenSSC.Services;

/// <summary>Makes sure OpenSSC runs once. A second launch asks the first one to show its window.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly StartupOptions _options;
    private readonly Mutex _mutex;
    private EventWaitHandle? _showSignal;

    private SingleInstance(StartupOptions options, Mutex mutex) => (_options, _mutex) = (options, mutex);

    /// <summary>Null when OpenSSC is running already (probably in the notification area). It has been asked to show its window then.</summary>
    public static SingleInstance? Claim(StartupOptions options)
    {
        var mutex = new Mutex(true, options.MutexName, out bool first);
        if (first) return new SingleInstance(options, mutex);
        mutex.Dispose();
        if (EventWaitHandle.TryOpenExisting(options.ShowEventName, out var show))
            using (show) show.Set();
        return null;
    }

    /// <summary>Calls <paramref name="show"/> on another thread each time OpenSSC is launched again.</summary>
    public void Listen(Action show)
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, _options.ShowEventName);
        var thread = new Thread(() =>
        {
            while (_showSignal.WaitOne()) show();
        }) { IsBackground = true, Name = "OpenSSC single instance" };
        thread.Start();
    }

    public void Dispose() => _mutex.Dispose();
}
