using Avalonia.Threading;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>
/// Ends OpenSSC: lets go of the devices, then shuts the app down. Letting go depends on Windows'
/// Bluetooth calls, so it gets a limited time, and OpenSSC ends whether it works or not.
/// </summary>
/// <param name="releaseDevices">Stops everything that uses Bluetooth.</param>
/// <param name="shutDown">Closes the windows and ends the message loop with an exit code.</param>
/// <param name="endProcess">Ends the process on the spot, for when even that hangs.</param>
public sealed class ExitSequence(Func<Task> releaseDevices, Action<int> shutDown, Action<int> endProcess, TimeProvider? time = null)
{
    /// <summary>The process's exit code when OpenSSC ends because of an error it didn't expect.</summary>
    public const int ErrorExitCode = 1;

    public static readonly TimeSpan ReleaseTime = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan LastResort = TimeSpan.FromSeconds(10);

    /// <summary>Shorter, because Windows is waiting: it tells the user when an app holds up signing out for long.</summary>
    public static readonly TimeSpan SignOutReleaseTime = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private ITimer? _lastResort;

    public bool HasStarted { get; private set; }

    public Task RunAsync() => RunAsync(exitCode: 0);

    /// <summary>
    /// For an error nobody caught on the UI thread. What still works is anyone's guess then, so OpenSSC
    /// ends, but it lets go of the devices first. <see cref="Program"/> tells the user afterwards.
    /// </summary>
    public void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unexpected error, OpenSSC has to close", e.Exception);
        e.Handled = true;
        RunAsync(ErrorExitCode).LogFailure("Exiting");
    }

    private async Task RunAsync(int exitCode)
    {
        if (HasStarted) return;
        HasStarted = true;
        Log.Info("OpenSSC exiting");
        _lastResort = _time.CreateTimer(_ => endProcess(exitCode), null, LastResort, Timeout.InfiniteTimeSpan);
        try
        {
            await releaseDevices().WaitAsync(ReleaseTime, _time);
        }
        catch (Exception ex)
        {
            Log.Error("Could not let go of every device; exiting anyway", ex);
        }
        shutDown(exitCode);
        // The message to the user can stay open for as long as they like.
        if (exitCode != 0) _lastResort.Dispose();
    }

    /// <summary>
    /// For when the app is already shutting down because Windows is signing out. The process can end as
    /// soon as this returns, so it blocks, and the work runs on another thread.
    /// </summary>
    public void ReleaseNow()
    {
        if (HasStarted) return;
        HasStarted = true;
        Log.Info("OpenSSC exiting because the user is signing out or the PC is shutting down");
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
