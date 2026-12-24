using System.Runtime.InteropServices;

namespace OpenSSC.Services;

/// <summary>A plain Windows message box, for when there is no user interface.</summary>
internal static partial class SystemMessage
{
    public static void ShowError(string text)
    {
        const uint errorIcon = 0x10, setForeground = 0x10000;
        _ = MessageBox(0, text, "OpenSSC", errorIcon | setForeground);
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);
}
