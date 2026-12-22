using System.Runtime.InteropServices;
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

public static partial class Program
{
    public static StartupOptions Options { get; private set; } = new(false, false);

    [STAThread]
    public static int Main(string[] args)
    {
        Options = StartupOptions.Parse(args);
        int exitCode;
        using (new Mutex(true, Options.MutexName, out bool firstInstance))
        {
            if (!firstInstance)
            {
                // Already running (probably in the notification area): ask it to show its window.
                if (EventWaitHandle.TryOpenExisting(Options.ShowEventName, out var show)) show.Set();
                return 0;
            }
            exitCode = Run(args);
        }
        // Without the mutex, so OpenSSC can be started again while the message is open.
        if (exitCode != 0) ShowProblem();
        return exitCode;
    }

    private static int Run(string[] args)
    {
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
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            // Mostly while starting; ExitSequence handles errors after that.
            Log.Error("Unexpected error, OpenSSC has to close", ex);
            return ExitSequence.ErrorExitCode;
        }
    }

    /// <summary>A plain Windows message box, because Avalonia has already stopped or never started.</summary>
    private static void ShowProblem()
    {
        const uint errorIcon = 0x10, setForeground = 0x10000;
        string details = Options.Demo ? "" : $" The log has the details:\n\n{FileLogSink.FilePath}";
        _ = MessageBox(0, $"OpenSSC ran into a problem and had to close. You can start it again.{details}", "OpenSSC", errorIcon | setForeground);
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
