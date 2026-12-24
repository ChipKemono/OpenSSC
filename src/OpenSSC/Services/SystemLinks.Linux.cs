using System.ComponentModel;
using System.Diagnostics;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

public static partial class SystemLinks
{
    /// <summary>The programs that can show Bluetooth settings, and the desktop each belongs to.</summary>
    private static readonly (string Desktop, string Program, string[] Arguments)[] BluetoothSettings =
    [
        ("KDE", "systemsettings", ["kcm_bluetooth"]),
        ("GNOME", "gnome-control-center", ["bluetooth"]),
        ("X-Cinnamon", "blueberry", []),
        ("", "blueman-manager", []),
    ];

    /// <summary>There is no common way to open them on Linux, so this tries the current desktop's program, then the others.</summary>
    public static void OpenBluetoothSettings()
    {
        var desktops = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':');
        foreach (var (_, program, arguments) in BluetoothSettings.OrderByDescending(s => desktops.Contains(s.Desktop, StringComparer.OrdinalIgnoreCase)))
        {
            try
            {
                Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false })?.Dispose();
                return;
            }
            catch (Win32Exception) { /* not installed */ }
        }
        Log.Warn("Could not open the Bluetooth settings: none of the known programs is installed");
    }
}
