namespace OpenSSC.Testing;

/// <summary>
/// A clock that only moves when a test moves it. Because the code under test runs on other threads,
/// a test first waits until that code is waiting for a given time (<see cref="ArmedAsync"/>) and then
/// lets the time pass, so nothing depends on how fast the machine is.
/// </summary>
public sealed class ManualClock : TimeProvider
{
    /// <summary>How long to wait, in real time, for code that never starts waiting. Only failing tests reach it.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();
    private readonly List<ManualTimer> _timers = [];
    private readonly List<(TimeSpan Due, TaskCompletionSource Signal)> _waiters = [];
    private DateTimeOffset _now = new(2026, 1, 2, 13, 45, 7, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate) return _now;
    }

    public override long GetTimestamp() => GetUtcNow().UtcTicks;

    /// <summary>Time left on every running timer, shortest first.</summary>
    public IReadOnlyList<TimeSpan> Armed
    {
        get { lock (_gate) return _timers.Select(t => t.At - _now).Order().ToArray(); }
    }

    /// <summary>Completes once something is waiting for exactly this long from now.</summary>
    public async Task ArmedAsync(TimeSpan due)
    {
        Task signal;
        lock (_gate)
        {
            if (_timers.Any(t => t.At - _now == due)) return;
            var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((due, source));
            signal = source.Task;
        }
        try { await signal.WaitAsync(Patience); }
        catch (TimeoutException)
        {
            throw new TimeoutException($"Nothing waited for {due}. Running timers: {string.Join(", ", Armed)}");
        }
    }

    /// <summary>
    /// Completes when something starts to wait for this long after this call. Unlike
    /// <see cref="ArmedAsync"/> it takes no notice of what is already waiting, for steps that wait for
    /// the same time one after the other. Call it from the point in the script where the step begins.
    /// </summary>
    public Task NextArmedAsync(TimeSpan due)
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) _waiters.Add((due, source));
        return source.Task.WaitAsync(Patience);
    }

    /// <summary>
    /// Completes once no timer is running, and fails if one stays. .NET releases a timer just after
    /// the code that waited for it resumes, so this can't be checked at a single instant.
    /// </summary>
    public Task IdleAsync() => Eventually.TrueAsync(() => Armed.Count == 0, "every timer stopped");

    /// <summary>Waits until something is waiting for this long, then lets that much time pass.</summary>
    public async Task PassAsync(TimeSpan due)
    {
        await ArmedAsync(due);
        Advance(due);
    }

    public void Advance(TimeSpan by)
    {
        DateTimeOffset end;
        lock (_gate) end = _now + by;
        while (true)
        {
            ManualTimer? next;
            lock (_gate)
            {
                next = _timers.Where(t => t.At <= end).MinBy(t => t.At);
                if (next is null)
                {
                    _now = end;
                    return;
                }
                if (next.At > _now) _now = next.At;
                if (next.Period > TimeSpan.Zero) next.At += next.Period;
                else _timers.Remove(next);
            }
            next.Fire();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset At;
        public TimeSpan Period;

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            var signals = new List<TaskCompletionSource>();
            lock (clock._gate)
            {
                clock._timers.Remove(this);
                if (dueTime == Timeout.InfiniteTimeSpan) return true;
                (At, Period) = (clock._now + dueTime, period);
                clock._timers.Add(this);
                signals.AddRange(clock._waiters.Where(w => w.Due == dueTime).Select(w => w.Signal));
                clock._waiters.RemoveAll(w => w.Due == dueTime);
            }
            foreach (var signal in signals) signal.TrySetResult();
            return true;
        }

        public void Dispose()
        {
            lock (clock._gate) clock._timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
