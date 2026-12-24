using System.Text;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>
/// Writes log lines to %LocalAppData%\OpenSSC\logs\openssc.log, or ~/.local/share/OpenSSC/logs/openssc.log
/// on Linux, rotating at 2 MB. Protocol traffic (trace lines) is included so problems with a specific
/// model can be diagnosed from a log.
/// </summary>
public sealed class FileLogSink(string? path = null) : ILogSink
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private readonly object _gate = new();
    private readonly string _path = path ?? FilePath;

    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "OpenSSC", "logs");

    public static string FilePath { get; } = Path.Combine(Directory, "openssc.log");

    public void Write(DateTime time, LogLevel level, string message)
    {
        var line = $"{time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}";
        System.Diagnostics.Debug.Write(line);
        lock (_gate)
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var info = new FileInfo(_path);
            if (info.Exists && info.Length > MaxBytes) Rotate();
            File.AppendAllText(_path, line, Encoding.UTF8);
        }
    }

    /// <summary>Another program can have either file open. Then this one just grows until a later line can rotate it.</summary>
    private void Rotate()
    {
        try
        {
            File.Move(_path, _path + ".1", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
