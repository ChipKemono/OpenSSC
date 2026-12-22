using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>
/// Ends OpenSSC: lets go of the devices, then shuts the app down. Letting go depends on Windows'
/// Bluetooth calls, so it gets a limited time, and OpenSSC ends whether it works or not.
/// </summary>
/// <param name="releaseDevices">Stops everything that uses Bluetooth.</param>
/// <param name="shutDown">Closes the windows and ends the message loop.</param>
/// <param name="endProcess">Ends the process on the spot, for when even that hangs.</param>
public sealed class ExitSequence(Func<Task> releaseDevices, Action shutDown, Action endProcess, TimeProvider? time = null)
{
    public static readonly TimeSpan ReleaseTime = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan LastResort = TimeSpan.FromSeconds(10);

    /// <summary>Shorter, because Windows is waiting: it tells the user when an app holds up signing out for long.</summary>
    public static readonly TimeSpan SignOutReleaseTime = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private ITimer? _lastResort;

    public bool HasStarted { get; private set; }

    public async Task RunAsync()
    {
        if (HasStarted) return;
        HasStarted = true;
        Log.Info("OpenSSC exiting");
        _lastResort = _time.CreateTimer(_ => endProcess(), null, LastResort, Timeout.InfiniteTimeSpan);
        try
        {
            await releaseDevices().WaitAsync(ReleaseTime, _time);
        }
        catch (Exception ex)
        {
            Log.Error("Could not let go of every device; exiting anyway", ex);
        }
        shutDown();
    }

    /// <summary>
    /// For when the app is already shutting down because Windows is signing out. The process can end as
    /// soon as this returns, so it blocks, and the work runs on another thread.
    /// </summary>
    public void ReleaseNow()
    {
        if (HasStarted) return;
        HasStarted = true;
        Log.Info("OpenSSC exiting because Windows is signing out or shutting down");
        try
        {
            Task.Run(releaseDevices).WaitAsync(SignOutReleaseTime, _time).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Error("Could not let go of every device; exiting anyway", ex);
        }
    }
}
