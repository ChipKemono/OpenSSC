using Avalonia.Controls;
using Avalonia.Interactivity;
using OpenSSC.Services;

namespace OpenSSC.Views;

/// <summary>Shown when no Sony device is paired with this PC.</summary>
public partial class EmptyStateView : UserControl
{
    public EmptyStateView() => InitializeComponent();

    private void OnBluetoothSettings(object? sender, RoutedEventArgs e) => SystemLinks.OpenBluetoothSettings();
}
