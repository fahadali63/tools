using Tools.Core.Presets;
using Tools.Core.Profiles;
using Xunit;

namespace Tools.Core.Tests;

public class ProfileSelectorTests
{
    private static readonly List<ToolbarProfile> Profiles =
    [
        new() { Id = "images", Extensions = ["png", "jpg"] },
        new() { Id = "docs", Extensions = ["docx", "pdf"] },
        new() { Id = "img-docs", IsFallback = true, Extensions = ["png", "pdf"] },
        new() { Id = "any", IsFallback = true },
    ];

    [Fact]
    public void Files_of_one_family_pick_that_profile() =>
        Assert.Equal("images", ProfileSelector.Select(Profiles, ["a.PNG", "b.jpg"])!.Id);

    [Fact]
    public void A_mix_picks_the_mixed_profile_that_covers_it() =>
        Assert.Equal("img-docs", ProfileSelector.Select(Profiles, ["a.png", "b.pdf"])!.Id);

    [Fact]
    public void An_uncovered_mix_falls_back_to_the_catch_all() =>
        Assert.Equal("any", ProfileSelector.Select(Profiles, ["a.png", "b.docx"])!.Id);

    [Fact]
    public void Built_in_profiles_only_reference_built_in_presets()
    {
        var ids = BuiltInData.CreatePresets().Select(p => p.Id).ToHashSet();
        Assert.All(BuiltInData.CreateProfiles().SelectMany(p => p.PresetIds), id => Assert.Contains(id, ids));
    }
}
