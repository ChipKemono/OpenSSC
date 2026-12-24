using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>User preferences, saved whenever one changes: to
/// %AppData%\OpenSSC\settings.json, or ~/.config/OpenSSC/settings.json on Linux.</summary>
public sealed partial class AppSettings : ObservableObject
{
    private static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "OpenSSC", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string? _path;
    private bool _loading;

    /// <summary>There is a file whose settings couldn't be read, to be set aside before a new one is written.</summary>
    private bool _unreadable;

    /// <summary>Settings that are not saved anywhere (tests and demo mode).</summary>
    public AppSettings() { }

    private AppSettings(string path) => _path = path;

    [ObservableProperty] private bool _connectionFlyouts = true;
    [ObservableProperty] private bool _modeFlyouts = true;
    [ObservableProperty] private bool _batteryFlyouts = true;
    [ObservableProperty] private bool _fastPairPopups = true;
    [ObservableProperty] private bool _logProtocolTraffic = true;

    /// <summary>Where the main window was; null until it has been closed once.</summary>
    [ObservableProperty] private WindowPlacement? _window;

    /// <summary>
    /// Fast Pair model IDs seen before a successful pairing, mapped to the model that was paired.
    /// Lets later pop-ups name the device straight away. Learned locally; never sent anywhere.
    /// </summary>
    public Dictionary<string, string> FastPairModels { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public void RememberFastPairModel(string modelId, string model)
    {
        FastPairModels[modelId] = model;
        Save();
    }

    public static AppSettings Load(string? path = null)
    {
        var settings = new AppSettings(path ?? DefaultPath);
        try
        {
            if (File.Exists(settings._path) && JsonSerializer.Deserialize<Data>(File.ReadAllText(settings._path!)) is { } data)
            {
                settings._loading = true;
                settings.ConnectionFlyouts = data.ConnectionFlyouts ?? settings.ConnectionFlyouts;
                settings.ModeFlyouts = data.ModeFlyouts ?? settings.ModeFlyouts;
                settings.BatteryFlyouts = data.BatteryFlyouts ?? settings.BatteryFlyouts;
                settings.FastPairPopups = data.FastPairPopups ?? settings.FastPairPopups;
                settings.LogProtocolTraffic = data.LogProtocolTraffic ?? settings.LogProtocolTraffic;
                settings.Window = data.Window;
                settings.FastPairModels = new(data.FastPairModels ?? [], StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not read settings", ex);
            settings._unreadable = true;
        }
        finally
        {
            settings._loading = false;
        }
        return settings;
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading) Save();
    }

    private void Save()
    {
        if (_path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            if (_unreadable && File.Exists(_path))
            {
                File.Move(_path, _path + ".bad", overwrite: true);
                Log.Warn($"The settings that couldn't be read are kept as {Path.GetFileName(_path)}.bad");
            }
            _unreadable = false;

            // Written next to the old file and then swapped, so a crash or power cut never leaves half a file.
            var data = new Data(ConnectionFlyouts, ModeFlyouts, BatteryFlyouts, FastPairPopups, LogProtocolTraffic, FastPairModels, Window);
            string temporary = _path + ".tmp";
            using (var file = File.Create(temporary))
            {
                JsonSerializer.Serialize(file, data, Json);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
    }

    /// <summary>The file. A setting it doesn't have, because an older version wrote it, keeps its default.</summary>
    private sealed record Data(
        bool? ConnectionFlyouts,
        bool? ModeFlyouts,
        bool? BatteryFlyouts,
        bool? FastPairPopups,
        bool? LogProtocolTraffic,
        Dictionary<string, string>? FastPairModels,
        WindowPlacement? Window);
}
