namespace OpenSSC.Services;

/// <summary>Starting OpenSSC when the user signs in. It then starts hidden in the notification area.</summary>
/// <param name="executable">Full path of the program to start.</param>
/// <param name="read">Gets the stored command, or null when there is none.</param>
/// <param name="write">Stores a command, or removes it when it is null.</param>
public sealed partial class StartupRegistration(string executable, Func<string?> read, Action<string?> write)
{
    /// <summary>File names differ in case only on Linux.</summary>
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// True when the system starts this copy of OpenSSC. An entry for another copy, or for the place this
    /// one was moved from, counts as off, so turning it on replaces that entry.
    /// </summary>
    public bool IsEnabled => read()?.Trim() is { } command &&
        (command.StartsWith($"\"{executable}\"", PathComparison) ||
         $"{command} ".StartsWith($"{executable} ", PathComparison));

    public void Set(bool enabled) => write(enabled ? $"\"{executable}\" --background" : null);
}
