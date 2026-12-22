using System.Collections;
using Avalonia;
using Avalonia.Controls;

namespace OpenSSC.Views.Features;

/// <summary>A row of vertical equaliser sliders, shared by the preset and custom equaliser cards.</summary>
public partial class EqBandsView : UserControl
{
    public static readonly StyledProperty<IEnumerable?> BandsProperty =
        AvaloniaProperty.Register<EqBandsView, IEnumerable?>(nameof(Bands));

    public EqBandsView() => InitializeComponent();

    public IEnumerable? Bands
    {
        get => GetValue(BandsProperty);
        set => SetValue(BandsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BandsProperty) Items.ItemsSource = Bands;
    }
}
