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
}

public static class Program
{
    public const string ShowEventName = @"Local\OpenSSC.ShowMainWindow";
    private const string MutexName = @"Local\OpenSSC.SingleInstance";

    public static StartupOptions Options { get; private set; } = new(false, false);

    [STAThread]
    public static int Main(string[] args)
    {
        Options = StartupOptions.Parse(args);

        // Demo mode runs alongside a real instance; a real instance is a single one.
        using var mutex = new Mutex(true, Options.Demo ? MutexName + ".Demo" : MutexName, out bool firstInstance);
        if (!firstInstance)
        {
            // Already running (probably in the notification area): ask it to show its window.
            if (!Options.Demo && EventWaitHandle.TryOpenExisting(ShowEventName, out var show)) show.Set();
            return 0;
        }

        Log.AddSink(new FileLogSink());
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
