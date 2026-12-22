using System.Text;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>
/// Writes log lines to %LocalAppData%\OpenSSC\logs\openssc.log, rotating at 2 MB. Protocol traffic
/// (trace lines) is included so problems with a specific model can be diagnosed from a log.
/// </summary>
public sealed class FileLogSink : ILogSink
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private readonly object _gate = new();

    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenSSC", "logs");

    public static string FilePath { get; } = Path.Combine(Directory, "openssc.log");

    public void Write(DateTime time, LogLevel level, string message)
    {
        var line = $"{time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}";
        System.Diagnostics.Debug.Write(line);
        lock (_gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var info = new FileInfo(FilePath);
            if (info.Exists && info.Length > MaxBytes)
            {
                var old = FilePath + ".1";
                if (File.Exists(old)) File.Delete(old);
                File.Move(FilePath, old);
            }
            File.AppendAllText(FilePath, line, Encoding.UTF8);
        }
    }
}
