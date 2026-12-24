using Microsoft.Win32;

namespace OpenSSC.Services;

/// <summary>Through the per-user Run key.</summary>
public sealed partial class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "OpenSSC";

    public static StartupRegistration ForThisApp() => new(Environment.ProcessPath!, ReadRunKey, WriteRunKey);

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
