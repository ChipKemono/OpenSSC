namespace OpenSSC.ViewModels.Features;

/// <summary>
/// Runs an action once a burst of triggers has settled, on the thread that created it. Used so a
/// slider being dragged sends one message when it stops, not one per pixel.
/// </summary>
public sealed class Debouncer(TimeSpan delay, Action action, TimeProvider? time = null) : IDisposable
{
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private ITimer? _timer;
    private bool _pending;

    /// <summary>True between a trigger and the action it leads to.</summary>
    public bool IsPending => _pending;

    public void Trigger()
    {
        _pending = true;
        _timer?.Dispose();
        _timer = _time.CreateTimer(_ => Post(), null, delay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Runs a pending action now.</summary>
    public void Flush()
    {
        _timer?.Dispose();
        _timer = null;
        Run();
    }

    private void Post()
    {
        if (_context is null) Run();
        else _context.Post(_ => Run(), null);
    }

    private void Run()
    {
        if (!_pending) return;
        _pending = false;
        action();
    }

    public void Dispose()
    {
        _pending = false;
        _timer?.Dispose();
    }
}
