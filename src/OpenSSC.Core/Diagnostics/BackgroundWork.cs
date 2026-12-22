namespace OpenSSC.Core.Diagnostics;

public static class BackgroundWork
{
    /// <summary>
    /// For work nobody waits for: a failure goes to the log at once, instead of whenever the garbage
    /// collector finds the task. Being cancelled is not a failure.
    /// </summary>
    public static async void LogFailure(this Task work, string what)
    {
        try { await work.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Error($"{what} failed", ex); }
    }
}
