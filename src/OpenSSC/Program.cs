using Avalonia;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Services;

namespace OpenSSC;

/// <summary>Command-line switches.</summary>
/// <param name="StartInBackground"><c>--background</c>: start in the notification area (used by Start with Windows).</param>
/// <param name="Demo"><c>--demo</c>: show simulated devices instead of real ones, for trying the app or working on the UI without hardware.</param>
public sealed record StartupOptions(bool StartInBackground, bool Demo)
{
    public static StartupOptions Parse(string[] args) => new(
        args.Contains("--background", StringComparer.OrdinalIgnoreCase),
        args.Contains("--demo", StringComparer.OrdinalIgnoreCase));

    /// <summary>Held while OpenSSC runs, so it runs once.</summary>
    public string MutexName => Named("OpenSSC.SingleInstance");

    /// <summary>Set by a second launch, to ask the running one to show its window.</summary>
    public string ShowEventName => Named("OpenSSC.ShowMainWindow");

    /// <summary>Demo mode runs alongside the real OpenSSC, so each has its own names.</summary>
    private string Named(string name) => $@"Local\{name}{(Demo ? ".Demo" : "")}";
}

public static class Program
{
    public static StartupOptions Options { get; private set; } = new(false, false);

    [STAThread]
    public static int Main(string[] args)
    {
        Options = StartupOptions.Parse(args);

        using var mutex = new Mutex(true, Options.MutexName, out bool firstInstance);
        if (!firstInstance)
        {
            // Already running (probably in the notification area): ask it to show its window.
            if (EventWaitHandle.TryOpenExisting(Options.ShowEventName, out var show)) show.Set();
            return 0;
        }

        // Not in demo mode: the log is for problems with real devices, and the real OpenSSC may be writing to it.
        if (!Options.Demo) Log.AddSink(new FileLogSink());
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("Unhandled exception", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };

        Log.Info($"OpenSSC {typeof(Program).Assembly.GetName().Version?.ToString(3)} starting" +
                 $"{(Options.StartInBackground ? " in the background" : "")}{(Options.Demo ? " in demo mode" : "")}");
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
