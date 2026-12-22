using Avalonia.Controls;
using Avalonia.Media;
using FluentAvalonia.UI.Controls;
using OpenSSC.ViewModels.Features;

namespace OpenSSC.Views.Features;

/// <summary>
/// Base class for feature card views. Every card's root content is an <see cref="FASettingsExpander"/>;
/// this sets its icon from the view-model's glyph. (Icon sources are not controls, so they can't
/// take a binding to the data context.)
/// </summary>
public class FeatureView : UserControl
{
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is FeatureViewModel feature && Content is FASettingsExpander card)
            card.IconSource = new FAFontIconSource { Glyph = feature.Glyph, FontFamily = IconFont };
    }
}
