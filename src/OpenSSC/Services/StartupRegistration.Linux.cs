using System.Text;

namespace OpenSSC.Services;

/// <summary>Through an autostart entry (freedesktop.org), which every common desktop reads.</summary>
public sealed partial class StartupRegistration
{
    private const string ExecKey = "Exec=";

    public static StartupRegistration ForThisApp() => ForFile(Environment.ProcessPath!, Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "autostart", "openssc.desktop"));

    internal static StartupRegistration ForFile(string executable, string file) =>
        new(executable, () => ReadEntry(file), command => WriteEntry(file, command));

    private static string? ReadEntry(string file)
    {
        if (!File.Exists(file)) return null;
        var lines = File.ReadAllLines(file);
        // Desktops turn an entry off by adding one of these instead of deleting the file.
        if (lines.Contains("Hidden=true") || lines.Contains("X-GNOME-Autostart-enabled=false")) return null;
        return lines.FirstOrDefault(l => l.StartsWith(ExecKey, StringComparison.Ordinal)) is { } line ? Unescape(line[ExecKey.Length..]) : null;
    }

    private static void WriteEntry(string file, string? command)
    {
        if (command is null)
        {
            File.Delete(file);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"""
            [Desktop Entry]
            Type=Application
            Name=OpenSSC
            Comment=Settings for Sony headphones, earbuds and speakers
            {ExecKey}{Escape(command)}
            Terminal=false

            """.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Escapes the path between the quotes, as the desktop entry specification asks: once for the
    /// quoted argument, then once for the value of a key. A % would start a field code.
    /// </summary>
    private static string Escape(string command)
    {
        int end = command.LastIndexOf('"');
        var text = new StringBuilder();
        foreach (char c in command[1..end])
        {
            if (c is '"' or '`' or '$') text.Append(@"\\").Append(c);
            else if (c == '\\') text.Append(@"\\\\");
            else if (c == '%') text.Append("%%");
            else text.Append(c);
        }
        return $"\"{text}\"{command[(end + 1)..]}";
    }

    /// <summary>The reverse, for any entry: also one the user wrote.</summary>
    private static string Unescape(string value)
    {
        value = value.Replace(@"\\", @"\");
        var text = new StringBuilder();
        for (int i = 0; i < value.Length; i++)
        {
            bool isEscape = i + 1 < value.Length && ((value[i] == '\\' && value[i + 1] is '"' or '`' or '$' or '\\') || (value[i] == '%' && value[i + 1] == '%'));
            text.Append(isEscape ? value[++i] : value[i]);
        }
        return text.ToString();
    }
}
