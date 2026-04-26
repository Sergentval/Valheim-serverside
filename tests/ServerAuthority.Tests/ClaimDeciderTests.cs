using ServerAuthority;
using Xunit;

namespace ServerAuthority.Tests;

public class ClaimDeciderTests
{
    [Fact]
    public void Player_is_never_claimed_even_with_all_toggles_on()
    {
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Player, FakeConfigToggles.AllOn()));
    }

    [Fact]
    public void Player_is_never_claimed_when_master_disabled()
    {
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Player, FakeConfigToggles.AllOff()));
    }

    [Fact]
    public void Master_disabled_blocks_all_categories()
    {
        var off = new FakeConfigToggles { Enabled = false }; // categories still on
        foreach (ZdoCategory cat in System.Enum.GetValues(typeof(ZdoCategory)))
            Assert.False(ClaimDecider.ShouldClaim(cat, off));
    }

    [Theory]
    [InlineData(ZdoCategory.Mob)]
    [InlineData(ZdoCategory.Item)]
    [InlineData(ZdoCategory.Structure)]
    [InlineData(ZdoCategory.Vehicle)]
    [InlineData(ZdoCategory.Tameable)]
    [InlineData(ZdoCategory.Projectile)]
    [InlineData(ZdoCategory.Terrain)]
    [InlineData(ZdoCategory.Other)]
    public void Each_category_claimed_when_its_toggle_on(ZdoCategory cat)
    {
        Assert.True(ClaimDecider.ShouldClaim(cat, FakeConfigToggles.AllOn()));
    }

    [Fact]
    public void Mob_off_only_blocks_mob()
    {
        var t = new FakeConfigToggles { ClaimMobs = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Mob, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Item, t));
    }

    [Fact]
    public void Item_off_only_blocks_item()
    {
        var t = new FakeConfigToggles { ClaimItems = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Item, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Mob, t));
    }

    [Fact]
    public void Structure_off_only_blocks_structure()
    {
        var t = new FakeConfigToggles { ClaimStructures = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Structure, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Vehicle, t));
    }

    [Fact]
    public void Vehicle_off_only_blocks_vehicle()
    {
        var t = new FakeConfigToggles { ClaimVehicles = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Vehicle, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Tameable, t));
    }

    [Fact]
    public void Tameable_off_only_blocks_tameable()
    {
        var t = new FakeConfigToggles { ClaimTameables = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Tameable, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Projectile, t));
    }

    [Fact]
    public void Projectile_off_only_blocks_projectile()
    {
        var t = new FakeConfigToggles { ClaimProjectiles = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Projectile, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Terrain, t));
    }

    [Fact]
    public void Terrain_off_only_blocks_terrain()
    {
        var t = new FakeConfigToggles { ClaimTerrain = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Terrain, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Other, t));
    }

    [Fact]
    public void Other_off_only_blocks_other()
    {
        var t = new FakeConfigToggles { ClaimOther = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Other, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Mob, t));
    }
}
