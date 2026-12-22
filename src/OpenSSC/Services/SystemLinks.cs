using System.Diagnostics;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>Opens Windows Settings pages and folders.</summary>
public static class SystemLinks
{
    public static void OpenBluetoothSettings() => Open("ms-settings:bluetooth");

    public static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex)
        {
            Log.Error($"Could not create {path}", ex);
            return;
        }
        Open(path);
    }

    private static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error($"Could not open {target}", ex);
        }
    }
}
