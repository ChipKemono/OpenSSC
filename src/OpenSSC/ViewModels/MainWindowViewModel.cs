using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Services;

namespace OpenSSC.ViewModels;

/// <summary>Placeholder page shown when no Sony device is paired.</summary>
public sealed class EmptyStateViewModel(DeviceRegistry registry)
{
    public DeviceRegistry Registry { get; } = registry;
}

/// <summary>
/// The main window: the list of paired Sony devices on the left, and the selected device's page
/// (or Settings) on the right.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private DeviceViewModel? _deviceBeforeSettings;

    public MainWindowViewModel(DeviceRegistry registry, SettingsViewModel settings)
    {
        Registry = registry;
        Settings = settings;
        EmptyState = new EmptyStateViewModel(registry);
        registry.Devices.CollectionChanged += OnDevicesChanged;
        foreach (var device in registry.Devices) device.PropertyChanged += OnDevicePropertyChanged;
        SelectBest();
    }

    public DeviceRegistry Registry { get; }
    public SettingsViewModel Settings { get; }
    public EmptyStateViewModel EmptyState { get; }
    public ObservableCollection<DeviceViewModel> Devices => Registry.Devices;

    public bool HasDevices => Devices.Count > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CurrentPage))] private DeviceViewModel? _selectedDevice;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CurrentPage))] private bool _isSettingsOpen;

    /// <summary>What the content area shows; the view picks a template by type.</summary>
    public object CurrentPage => IsSettingsOpen ? Settings : SelectedDevice ?? (object)EmptyState;

    partial void OnSelectedDeviceChanged(DeviceViewModel? value)
    {
        if (value is not null) IsSettingsOpen = false;
    }

    partial void OnIsSettingsOpenChanged(bool value)
    {
        if (value) (_deviceBeforeSettings, SelectedDevice) = (SelectedDevice, null);
        else if (SelectedDevice is null) SelectBest();
    }

    [RelayCommand]
    private void OpenSettings() => IsSettingsOpen = true;

    /// <summary>Goes back to the device that was shown before.</summary>
    [RelayCommand]
    private void CloseSettings()
    {
        if (_deviceBeforeSettings is { } device && Devices.Contains(device)) SelectedDevice = device;
        IsSettingsOpen = false;
    }

    [RelayCommand]
    private static void OpenBluetoothSettings() => SystemLinks.OpenBluetoothSettings();

    private void OnDevicesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (DeviceViewModel device in e.NewItems) device.PropertyChanged += OnDevicePropertyChanged;
        if (e.OldItems is not null)
            foreach (DeviceViewModel device in e.OldItems) device.PropertyChanged -= OnDevicePropertyChanged;
        OnPropertyChanged(nameof(HasDevices));
        if (SelectedDevice is null || !Devices.Contains(SelectedDevice)) SelectBest();
    }

    /// <summary>Jump to a device when it connects, unless another connected device is already shown.</summary>
    private void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DeviceViewModel.State) || sender is not DeviceViewModel { IsConnected: true } device) return;
        if (!IsSettingsOpen && SelectedDevice is not { IsConnected: true }) SelectedDevice = device;
    }

    private void SelectBest()
    {
        if (IsSettingsOpen) return;
        SelectedDevice = Devices.FirstOrDefault(d => d.IsConnected) ?? Devices.FirstOrDefault();
    }
}
