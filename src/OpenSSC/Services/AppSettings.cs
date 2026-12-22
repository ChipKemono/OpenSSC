using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Services;

/// <summary>User preferences, saved to %AppData%\OpenSSC\settings.json whenever one changes.</summary>
public sealed partial class AppSettings : ObservableObject
{
    private static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenSSC", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string? _path;
    private bool _loading;

    /// <summary>Settings that are not saved anywhere (tests and demo mode).</summary>
    public AppSettings() { }

    private AppSettings(string path) => _path = path;

    [ObservableProperty] private bool _connectionFlyouts = true;
    [ObservableProperty] private bool _modeFlyouts = true;
    [ObservableProperty] private bool _batteryFlyouts = true;
    [ObservableProperty] private bool _fastPairPopups = true;
    [ObservableProperty] private bool _logProtocolTraffic = true;

    /// <summary>
    /// Fast Pair model IDs seen before a successful pairing, mapped to the model that was paired.
    /// Lets later pop-ups name the device straight away. Learned locally; never sent anywhere.
    /// </summary>
    public Dictionary<string, string> FastPairModels { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool StartWithWindows
    {
        get => StartupRegistration.IsEnabled;
        set
        {
            if (value == StartupRegistration.IsEnabled) return;
            StartupRegistration.Set(value);
            OnPropertyChanged();
        }
    }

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
                settings.ConnectionFlyouts = data.ConnectionFlyouts;
                settings.ModeFlyouts = data.ModeFlyouts;
                settings.BatteryFlyouts = data.BatteryFlyouts;
                settings.FastPairPopups = data.FastPairPopups;
                settings.LogProtocolTraffic = data.LogProtocolTraffic ?? true;
                settings.FastPairModels = new(data.FastPairModels ?? [], StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not read settings", ex);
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
        if (!_loading && e.PropertyName != nameof(StartWithWindows)) Save();
    }

    private void Save()
    {
        if (_path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var data = new Data(ConnectionFlyouts, ModeFlyouts, BatteryFlyouts, FastPairPopups, LogProtocolTraffic, FastPairModels);
            File.WriteAllText(_path, JsonSerializer.Serialize(data, Json));
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
    }

    private sealed record Data(
        bool ConnectionFlyouts,
        bool ModeFlyouts,
        bool BatteryFlyouts,
        bool FastPairPopups,
        bool? LogProtocolTraffic,
        Dictionary<string, string>? FastPairModels);
}
