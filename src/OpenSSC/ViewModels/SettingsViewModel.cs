using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Services;

namespace OpenSSC.ViewModels;

/// <summary>The app's own settings page.</summary>
/// <param name="startup">Null in demo mode, which can't change whether OpenSSC starts with Windows.</param>
public sealed partial class SettingsViewModel(
    AppSettings settings, Action<DeviceNotice> showFlyout, Func<Task> quit, StartupRegistration? startup = null) : ObservableObject
{
    private readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new SynchronizationContext();
    private bool? _refused;
    private int _testStep;

    public AppSettings Settings { get; } = settings;

    public bool CanStartWithWindows => startup is not null;

    public string StartWithWindowsDescription => CanStartWithWindows
        ? "Start in the notification area when you sign in, so flyouts work right away"
        : "Not available in demo mode";

    public bool StartWithWindows
    {
        get
        {
            try { return _refused ?? startup is { IsEnabled: true }; }
            catch (Exception ex)
            {
                Log.Error("Could not read whether OpenSSC starts with Windows", ex);
                return false;
            }
        }
        set
        {
            if (startup is null || value == StartWithWindows) return;
            try
            {
                startup.Set(value);
                StartupProblem = null;
            }
            catch (Exception ex)
            {
                Log.Error("Could not change whether OpenSSC starts with Windows", ex);
                StartupProblem = "Windows didn't let OpenSSC change this. The log has the details.";
                // The switch only goes back when it sees the value change, and not while it is setting it.
                _refused = value;
                _ui.Post(_ =>
                {
                    _refused = null;
                    OnPropertyChanged(nameof(StartWithWindows));
                }, null);
            }
            OnPropertyChanged();
        }
    }

    [ObservableProperty] private string? _startupProblem;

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
