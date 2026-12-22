using Avalonia.Controls;
using Avalonia.Interactivity;
using OpenSSC.Services;

namespace OpenSSC.Views;

/// <summary>Device name, model, codec and battery, plus the not-connected and error states.</summary>
public partial class DeviceHeaderView : UserControl
{
    public DeviceHeaderView() => InitializeComponent();

    private void OnBluetoothSettings(object? sender, RoutedEventArgs e) => SystemLinks.OpenBluetoothSettings();
}
