using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.ViewModels.Features;

namespace OpenSSC.ViewModels;

/// <summary>One tab of a device page and the cards in it.</summary>
public sealed partial class FeatureSectionViewModel(FeatureSection section) : ObservableObject
{
    public FeatureSection Section { get; } = section;
    public string Title { get; } = FeatureSectionInfo.Title(section);
    public string Glyph { get; } = FeatureSectionInfo.Glyph(section);
    public ObservableCollection<FeatureViewModel> Features { get; } = new();

    public bool HasVisibleFeatures => Features.Any(f => f.IsAvailable);
}
