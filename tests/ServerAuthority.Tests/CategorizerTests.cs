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

    [Theory]
    [InlineData("Greydwarf")]
    [InlineData("Greyling")]
    [InlineData("Troll")]
    [InlineData("Boar")]                       // wild boar (not tame) — see Tameable cases for tamed
    [InlineData("Deer")]
    [InlineData("Skeleton")]
    [InlineData("Draugr")]
    [InlineData("Wraith")]
    [InlineData("Surtling")]
    [InlineData("Drake")]
    [InlineData("Wolf")]
    [InlineData("Lox")]
    [InlineData("Goblin")]
    [InlineData("Serpent")]
    [InlineData("Eikthyr")]                    // boss
    [InlineData("gd_king")]                    // Elder
    [InlineData("Bonemass")]
    [InlineData("Dragon")]                     // Moder
    [InlineData("GoblinKing")]                 // Yagluth
    public void Mob_prefabs_classify_as_Mob(string name)
    {
        Assert.Equal(ZdoCategory.Mob, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("Wood")]
    [InlineData("Stone")]
    [InlineData("Coal")]
    [InlineData("Coins")]
    [InlineData("BoneFragments")]
    [InlineData("LeatherScraps")]
    [InlineData("DeerHide")]
    [InlineData("TrollHide")]
    [InlineData("WolfPelt")]
    public void Item_prefabs_classify_as_Item(string name)
    {
        // ItemDrop instances; identified by exact name match in the table.
        Assert.Equal(ZdoCategory.Item, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("Karve")]
    [InlineData("Raft")]
    [InlineData("VikingShip")]
    [InlineData("Cart")]
    public void Vehicle_prefabs_classify_as_Vehicle(string name)
    {
        Assert.Equal(ZdoCategory.Vehicle, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("Wolf_tame")]                  // tamed wolf (separate prefab? game's actual scheme TBD at runtime)
    [InlineData("Boar_piggy")]                 // tamed boar variant
    [InlineData("Lox_calf")]
    public void Tameable_variant_prefabs_classify_as_Tameable(string name)
    {
        Assert.Equal(ZdoCategory.Tameable, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("arrow_wood")]
    [InlineData("arrow_flint")]
    [InlineData("arrow_bronze")]
    [InlineData("arrow_iron")]
    [InlineData("arrow_silver")]
    [InlineData("arrow_needle")]
    [InlineData("arrow_obsidian")]
    [InlineData("arrow_fire")]
    [InlineData("arrow_frost")]
    [InlineData("arrow_poison")]
    public void Projectile_prefabs_classify_as_Projectile(string name)
    {
        Assert.Equal(ZdoCategory.Projectile, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("_TerrainCompiler")]
    [InlineData("TerrainModifier")]
    public void Terrain_prefabs_classify_as_Terrain(string name)
    {
        Assert.Equal(ZdoCategory.Terrain, Categorizer.Classify(name));
    }
}
