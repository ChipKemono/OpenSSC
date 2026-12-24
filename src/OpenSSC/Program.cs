using Avalonia;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Services;

namespace OpenSSC;

/// <summary>Command-line switches.</summary>
/// <param name="StartInBackground"><c>--background</c>: start in the notification area (used when it starts with the system).</param>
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

    internal static SingleInstance? Instance { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        Options = StartupOptions.Parse(args);
        int exitCode;
        using (var instance = SingleInstance.Claim(Options))
        {
            if (instance is null) return 0; // the running one shows its window
            Instance = instance;
            exitCode = Run(args);
        }
        // After letting go of the claim, so OpenSSC can be started again while the message is open.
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

    /// <summary>Tells the user with the system's own means, because Avalonia has already stopped or never started.</summary>
    private static void ShowProblem()
    {
        string details = Options.Demo ? "" : $" The log has the details:\n\n{FileLogSink.FilePath}";
        SystemMessage.ShowError($"OpenSSC ran into a problem and had to close. You can start it again.{details}");
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
