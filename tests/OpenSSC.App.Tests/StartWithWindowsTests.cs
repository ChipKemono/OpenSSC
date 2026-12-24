using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC.AppTests;

/// <summary>The "Start with Windows" switch, with a variable in place of the registry value.</summary>
[Collection("Headless UI")]
public class StartWithWindowsTests
{
    private const string Exe = @"C:\Apps\OpenSSC\OpenSSC.exe";

    private string? _stored;

    private StartupRegistration Registration => new(Exe, () => _stored, command => _stored = command);

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData(@"""C:\Apps\OpenSSC\OpenSSC.exe"" --background", true)]
    [InlineData(@"C:\Apps\OpenSSC\OpenSSC.exe --background", true)]
    [InlineData(@"C:\Apps\OpenSSC\OpenSSC.exe", true)]
    [InlineData(@"""D:\Old\OpenSSC.exe"" --background", false)]
    [InlineData(@"C:\Apps\OpenSSC\OpenSSC.exe.old", false)]
    public void Is_on_only_when_Windows_starts_this_copy(string? stored, bool on)
    {
        _stored = stored;
        Assert.Equal(on, Registration.IsEnabled);
    }

    [Fact]
    public void Case_matters_only_where_file_names_differ_in_it()
    {
        _stored = @"""c:\apps\openssc\openssc.EXE""";
        Assert.Equal(OperatingSystem.IsWindows(), Registration.IsEnabled);
    }

    [Fact]
    public void Turning_it_on_replaces_the_entry_of_another_copy()
    {
        _stored = @"""D:\Old\OpenSSC.exe"" --background";
        var settings = Settings(Registration);

        settings.StartWithSystem = true;
        Assert.Equal(@"""C:\Apps\OpenSSC\OpenSSC.exe"" --background", _stored);
        Assert.True(settings.StartWithSystem);

        settings.StartWithSystem = false;
        Assert.Null(_stored);
        Assert.False(settings.StartWithSystem);
    }

    [Fact]
    public async Task The_switch_goes_back_and_says_so_when_Windows_refuses()
    {
        bool refuses = true;
        var registration = new StartupRegistration(Exe, () => _stored, command =>
        {
            if (refuses) throw new UnauthorizedAccessException("Requested registry access is not allowed.");
            _stored = command;
        });
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(() =>
        {
            var view = new SettingsView { DataContext = Settings(registration) };
            var window = new Window { Content = view, Width = 1000, Height = 1400 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var toggle = SwitchOf(view);
            var message = view.GetVisualDescendants().OfType<FAInfoBar>().Single();
            Assert.False(toggle.IsChecked);
            Assert.False(message.IsVisible);

            toggle.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.False(toggle.IsChecked);
            Assert.True(message.IsVisible);

            refuses = false;
            toggle.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(toggle.IsChecked);
            Assert.False(message.IsVisible);
            window.Close();
        }, TestContext.Current.CancellationToken);
        Assert.NotNull(_stored);
    }

    [Fact]
    public async Task The_switch_is_disabled_in_demo_mode()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(() =>
        {
            var view = new SettingsView { DataContext = Settings(null) };
            var window = new Window { Content = view, Width = 1000, Height = 1400 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.False(SwitchOf(view).IsEffectivelyEnabled);
            Assert.False(SwitchOf(view).IsChecked);
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Not available in demo mode");
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    private static SettingsViewModel Settings(StartupRegistration? startup) =>
        new(new AppSettings(), _ => { }, () => Task.CompletedTask, startup);

    private static ToggleSwitch SwitchOf(SettingsView view) => view.GetVisualDescendants().OfType<FASettingsExpander>()
        .Single(e => Equals(e.Header, PlatformText.StartWithSystem)).GetVisualDescendants().OfType<ToggleSwitch>().Single();
}
