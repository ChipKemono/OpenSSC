using OpenSSC.Services;
using Tmds.DBus.Protocol;

namespace OpenSSC.AppTests.BlueZ;

/// <summary>In the collection of the window tests, which close windows and so look at the same state.</summary>
[Collection("Headless UI")]
public class SystemTrayTests
{
    [Fact]
    public async Task Follows_whether_the_desktop_has_a_tray()
    {
        using var daemon = new PrivateBus();
        try
        {
            await SystemTray.WatchAsync(daemon.Address);
            Assert.False(SystemTray.IsAvailable);

            using (var panel = new DBusConnection(daemon.Address))
            {
                await panel.ConnectAsync();
                await panel.RequestNameAsync("org.kde.StatusNotifierWatcher");
                await TestSupport.WaitUntil(() => SystemTray.IsAvailable);
            }
            await TestSupport.WaitUntil(() => !SystemTray.IsAvailable);
        }
        finally
        {
            SystemTray.StopWatching(); // the window tests rely on a tray
        }
    }
}
