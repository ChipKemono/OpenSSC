namespace OpenSSC.Core.Diagnostics;

public enum LogLevel { Trace, Info, Warn, Error }

/// <summary>Receives log lines. The app registers a file sink; tests can register a list.</summary>
public interface ILogSink
{
    void Write(DateTime time, LogLevel level, string message);
}

/// <summary>
/// Process-wide logger used by every OpenSSC project. Libraries only write here; the host app
/// decides where lines end up by adding sinks. Trace lines carry raw protocol traffic. Bluetooth
/// addresses are masked in every line.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();
    private static ILogSink[] _sinks = [];

    /// <summary>When false, <see cref="Trace"/> lines (protocol traffic) are dropped.</summary>
    public static bool TraceEnabled { get; set; } = true;

    public static void AddSink(ILogSink sink)
    {
        lock (Gate) _sinks = [.. _sinks, sink];
    }

    public static void RemoveSink(ILogSink sink)
    {
        lock (Gate) _sinks = _sinks.Where(s => s != sink).ToArray();
    }

    public static void Trace(string message)
    {
        if (TraceEnabled) Write(LogLevel.Trace, message);
    }

    public static void Info(string message) => Write(LogLevel.Info, message);
    public static void Warn(string message) => Write(LogLevel.Warn, message);

    public static void Error(string message, Exception? ex = null) =>
        Write(LogLevel.Error, ex is null ? message : $"{message}: {ex}");

    private static void Write(LogLevel level, string message)
    {
        var now = DateTime.Now;
        message = LogText.MaskAddresses(message);
        foreach (var sink in Volatile.Read(ref _sinks))
        {
            try { sink.Write(now, level, message); }
            catch { /* A failing sink must never take the app down. */ }
        }
    }
}
