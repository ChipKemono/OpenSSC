using System.Collections.Concurrent;

namespace OpenSSC.Core.Tests;

/// <summary>
/// A minimal single-threaded synchronisation context, standing in for the UI thread so that
/// <see cref="Devices.DeviceConnection"/> runs exactly as it does in the app.
/// </summary>
internal sealed class SingleThreadContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

    public override void Post(SendOrPostCallback d, object? state)
    {
        // Late callbacks (after the test body finished) are dropped, as a closed window would.
        try { _queue.Add((d, state)); }
        catch (InvalidOperationException) { }
    }

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public static Task RunAsync(Func<Task> body)
    {
        var done = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            var context = new SingleThreadContext();
            SetSynchronizationContext(context);
            var task = body();
            task.ContinueWith(_ => context._queue.CompleteAdding(), TaskScheduler.Default);
            foreach (var (callback, state) in context._queue.GetConsumingEnumerable()) callback(state);
            if (task.IsFaulted) done.SetException(task.Exception!.InnerExceptions);
            else done.SetResult();
        }) { IsBackground = true, Name = "test UI thread" };
        thread.Start();
        return done.Task;
    }
}
