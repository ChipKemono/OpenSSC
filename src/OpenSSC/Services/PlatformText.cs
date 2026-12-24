namespace OpenSSC.Services;

/// <summary>Texts that name something of the system, where Windows and Linux differ.</summary>
public static class PlatformText
{
    private static readonly bool Windows = OperatingSystem.IsWindows();

    public static string StartWithSystem { get; } = Windows ? "Start with Windows" : "Start when you sign in";

    public static string StartWithSystemDescription { get; } = Windows
        ? "Start in the notification area when you sign in, so flyouts work right away"
        : "Start in the system tray, so notifications work right away";

    public static string StartWithSystemNotChanged { get; } = $"{StartWithSystem} wasn't changed";

    public static string StartupRefused { get; } = Windows
        ? "Windows didn't let OpenSSC change this. The log has the details."
        : "The autostart entry couldn't be changed. The log has the details.";

    public static string NoticesSection { get; } = Windows ? "Flyouts" : "Notifications";

    public static string Notices { get; } = Windows ? "Device flyouts" : "Device notifications";

    public static string NoticesDescription { get; } = Windows
        ? "Windows-style pop-ups above the taskbar. They never take focus, and clicks pass through them."
        : "Shown by your desktop, in its own style. Click one to open OpenSSC.";

    public static string TestNotice { get; } = Windows ? "Show a test flyout" : "Show a test notification";

    public static string QuitDescription { get; } = Windows
        ? "Closing the window keeps OpenSSC running in the notification area"
        : "Closing the window keeps OpenSSC running in the system tray, or minimised when there is no tray";

    public static string NoAdapter { get; } = Windows
        ? "This PC has no Bluetooth adapter, or Windows can't use it. Plug one in, or check it in Device Manager."
        : "This PC has no Bluetooth adapter, or the Bluetooth service (BlueZ) isn't running. Plug one in, or start the service.";

    public static string CannotListDevices { get; } = Windows
        ? "Windows didn't let OpenSSC see the paired Bluetooth devices. Restarting OpenSSC may help; the log has the details."
        : "OpenSSC couldn't connect to the system's Bluetooth service. Restarting OpenSSC may help; the log has the details.";

    public static string BluetoothSettings { get; } = Windows ? "Windows Bluetooth settings" : "Bluetooth settings";
}
