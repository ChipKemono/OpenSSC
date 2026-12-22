using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Services;

namespace OpenSSC.ViewModels;

/// <summary>The app's own settings page.</summary>
public sealed partial class SettingsViewModel(AppSettings settings, Action<DeviceNotice> showFlyout, Func<Task> quit)
{
    private int _testStep;

    public AppSettings Settings { get; } = settings;

    public string VersionText { get; } = $"OpenSSC {typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3)}";

    public string LicenseText =>
        "Free software under the GNU General Public License, version 3 or later. It comes with ABSOLUTELY NO WARRANTY. " +
        "An independent interoperability project, not made by or affiliated with Sony. Sony, WH-1000X, WF-1000X, LinkBuds, ULT, DSEE, STAMINA and Speak-to-Chat " +
        "are trademarks of Sony Group Corporation. Google Fast Pair is a trademark of Google LLC.";

    /// <summary>Cycles through the flyout styles so they can be checked without a device.</summary>
    [RelayCommand]
    private void TestFlyout()
    {
        DeviceNotice[] samples =
        [
            new(NoticeKind.Connected, Glyphs.Headphones, Progress: 85, Value: "85%"),
            new(NoticeKind.ModeChanged, Glyphs.Headphones, Text: "Noise cancelling"),
            new(NoticeKind.ModeChanged, Glyphs.Speaker, Text: "ULT 1 · Deep bass"),
            new(NoticeKind.ModeChanged, Glyphs.Lightbulb, Text: "Lights · Rave"),
            new(NoticeKind.LowBattery, Glyphs.Battery(18, false), Text: "Low battery", Value: "18%"),
            new(NoticeKind.Charging, Glyphs.Battery(40, true), Progress: 40, Value: "40%"),
        ];
        showFlyout(samples[_testStep++ % samples.Length]);
    }

    [RelayCommand]
    private static void OpenLogFolder() => SystemLinks.OpenFolder(FileLogSink.Directory);

    [RelayCommand]
    private Task Quit() => quit();
}
