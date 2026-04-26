using ServerAuthority;
using Xunit;

namespace ServerAuthority.Tests;

public class CategorizerTests
{
    [Theory]
    [InlineData("Player")]
    [InlineData("Player(Clone)")]
    public void Player_prefab_classifies_as_Player(string name)
    {
        Assert.Equal(ZdoCategory.Player, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SomeUnknownModdedPrefab")]
    [InlineData("definitely_not_a_real_prefab_xyz")]
    public void Unknown_prefab_classifies_as_Other(string? name)
    {
        Assert.Equal(ZdoCategory.Other, Categorizer.Classify(name));
    }
}
