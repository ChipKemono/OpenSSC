using OpenSSC.Core.Catalog;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>Every catalogue entry must be found by its own names, whichever way Windows lists them.</summary>
public class ModelCatalogTests
{
    [Theory]
    [InlineData("{0}")]
    [InlineData("LE_{0}")] // the Bluetooth LE side of a dual-mode device
    [InlineData("le_{0} ")]
    public void Match_FindsEveryEntryByItsNamesAndAliases(string pattern)
    {
        var wrong = from model in ModelCatalog.All
                    from name in model.Aliases.Prepend(model.Model)
                    let found = ModelCatalog.Match(string.Format(pattern, name))
                    where !ReferenceEquals(found, model)
                    select $"{name} → {found?.Model ?? "nothing"}";
        Assert.Empty(wrong);
    }

    [Fact]
    public void Names_AreUnique()
    {
        var names = ModelCatalog.All.SelectMany(m => m.Aliases.Prepend(m.Model)).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("LE_")]
    [InlineData("Surface Keyboard")]
    public void Match_FindsNothingInOtherNames(string? name) => Assert.Null(ModelCatalog.Match(name));

    [Fact]
    public void GuessFamily_AgreesWithTheCatalogueWhereItKnowsThePrefix()
    {
        // Prefixes shared by several kinds of speaker give the general kind.
        static bool IsClose(DeviceCategory guess, ModelInfo model) => guess == model.Category || guess != DeviceCategory.OverEar && model.IsSpeaker;
        Assert.All(ModelCatalog.All, model => Assert.True(ModelCatalog.GuessFamily("LE_" + model.Model) is { } guess && IsClose(guess, model), model.Model));
    }
}
