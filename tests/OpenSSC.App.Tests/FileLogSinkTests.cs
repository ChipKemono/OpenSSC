using OpenSSC.Core.Diagnostics;
using OpenSSC.Services;

namespace OpenSSC.AppTests;

/// <summary>The log file and its rotation, in a temporary folder.</summary>
public sealed class FileLogSinkTests : IDisposable
{
    private const int OverTheLimit = 2 * 1024 * 1024 + 1;
    private static readonly DateTime Time = new(2026, 1, 2, 13, 45, 7);

    private readonly string _folder = Directory.CreateTempSubdirectory("OpenSSC.Tests.").FullName;
    private readonly FileLogSink _sink;

    public FileLogSinkTests() => _sink = new FileLogSink(LogPath);

    private string LogPath => Path.Combine(_folder, "logs", "openssc.log");
    private string OldLogPath => LogPath + ".1";

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Lines_are_added_to_the_file()
    {
        _sink.Write(Time, LogLevel.Info, "one");
        _sink.Write(Time, LogLevel.Error, "two");

        Assert.Equal(["2026-01-02 13:45:07.000 [INFO] one", "2026-01-02 13:45:07.000 [ERROR] two"], File.ReadAllLines(LogPath));
    }

    [Fact]
    public void A_full_log_is_set_aside_and_replaces_the_one_before()
    {
        FillLog();
        File.WriteAllText(OldLogPath, "older");

        _sink.Write(Time, LogLevel.Info, "new");

        Assert.Equal("2026-01-02 13:45:07.000 [INFO] new", Assert.Single(File.ReadAllLines(LogPath)));
        Assert.Equal(OverTheLimit, new FileInfo(OldLogPath).Length);
    }

    /// <summary>For example while the user has the old log open in an editor that locks it.</summary>
    [Fact]
    public void Logging_goes_on_while_the_old_log_cannot_be_replaced()
    {
        FillLog();
        if (OperatingSystem.IsWindows())
        {
            using var editor = new FileStream(OldLogPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            _sink.Write(Time, LogLevel.Info, "kept");
        }
        else
        {
            // A lock doesn't stop a file from being replaced here, but a folder in its place does.
            Directory.CreateDirectory(OldLogPath);
            _sink.Write(Time, LogLevel.Info, "kept");
            Directory.Delete(OldLogPath);
        }
        Assert.EndsWith("[INFO] kept" + Environment.NewLine, File.ReadAllText(LogPath));

        _sink.Write(Time, LogLevel.Info, "after");

        Assert.Single(File.ReadAllLines(LogPath));
        Assert.EndsWith("[INFO] kept" + Environment.NewLine, File.ReadAllText(OldLogPath));
    }

    private void FillLog()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        File.WriteAllText(LogPath, new string('x', OverTheLimit));
    }
}
