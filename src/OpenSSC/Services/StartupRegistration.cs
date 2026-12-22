using Microsoft.Win32;

namespace OpenSSC.Services;

/// <summary>Start with Windows through the per-user Run key. OpenSSC then starts hidden in the notification area.</summary>
/// <param name="executable">Full path of the program to start.</param>
/// <param name="read">Gets the stored command, or null when there is none.</param>
/// <param name="write">Stores a command, or removes it when it is null.</param>
public sealed class StartupRegistration(string executable, Func<string?> read, Action<string?> write)
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "OpenSSC";

    public static StartupRegistration ForThisApp() => new(Environment.ProcessPath!, ReadRunKey, WriteRunKey);

    /// <summary>
    /// True when Windows starts this copy of OpenSSC. An entry for another copy, or for the place this
    /// one was moved from, counts as off, so turning it on replaces that entry.
    /// </summary>
    public bool IsEnabled => read()?.Trim() is { } command &&
        (command.StartsWith($"\"{executable}\"", StringComparison.OrdinalIgnoreCase) ||
         $"{command} ".StartsWith($"{executable} ", StringComparison.OrdinalIgnoreCase));

    public void Set(bool enabled) => write(enabled ? $"\"{executable}\" --background" : null);

    private static string? ReadRunKey()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    private static void WriteRunKey(string? command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (command is not null) key.SetValue(ValueName, command);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
