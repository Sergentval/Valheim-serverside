using System;
using System.Collections.Generic;

namespace ServerAuthority;

public static class Categorizer
{
    private static readonly Dictionary<string, ZdoCategory> _exact = new(StringComparer.Ordinal)
    {
        // Players
        ["Player"] = ZdoCategory.Player,

        // Mobs (creatures)
        ["Greydwarf"] = ZdoCategory.Mob,
        ["Greydwarf_Elite"] = ZdoCategory.Mob,
        ["Greydwarf_Shaman"] = ZdoCategory.Mob,
        ["Greyling"] = ZdoCategory.Mob,
        ["Troll"] = ZdoCategory.Mob,
        ["Boar"] = ZdoCategory.Mob,
        ["Deer"] = ZdoCategory.Mob,
        ["Neck"] = ZdoCategory.Mob,
        ["Skeleton"] = ZdoCategory.Mob,
        ["Skeleton_Poison"] = ZdoCategory.Mob,
        ["Draugr"] = ZdoCategory.Mob,
        ["Draugr_Elite"] = ZdoCategory.Mob,
        ["Draugr_Ranged"] = ZdoCategory.Mob,
        ["Wraith"] = ZdoCategory.Mob,
        ["Surtling"] = ZdoCategory.Mob,
        ["Drake"] = ZdoCategory.Mob,
        ["Wolf"] = ZdoCategory.Mob,
        ["Wolf_cub"] = ZdoCategory.Mob,
        ["Fenring"] = ZdoCategory.Mob,
        ["Fenring_Cultist"] = ZdoCategory.Mob,
        ["Lox"] = ZdoCategory.Mob,
        ["StoneGolem"] = ZdoCategory.Mob,
        ["Goblin"] = ZdoCategory.Mob,
        ["GoblinArcher"] = ZdoCategory.Mob,
        ["GoblinBrute"] = ZdoCategory.Mob,
        ["GoblinShaman"] = ZdoCategory.Mob,
        ["Serpent"] = ZdoCategory.Mob,
        ["Hatchling"] = ZdoCategory.Mob,
        ["Blob"] = ZdoCategory.Mob,
        ["BlobElite"] = ZdoCategory.Mob,
        ["Crow"] = ZdoCategory.Mob,
        ["Seagal"] = ZdoCategory.Mob,
        ["Fish1"] = ZdoCategory.Mob,
        ["Fish2"] = ZdoCategory.Mob,
        ["Fish3"] = ZdoCategory.Mob,

        // Bosses
        ["Eikthyr"] = ZdoCategory.Mob,
        ["gd_king"] = ZdoCategory.Mob,
        ["Bonemass"] = ZdoCategory.Mob,
        ["Dragon"] = ZdoCategory.Mob,
        ["GoblinKing"] = ZdoCategory.Mob,

        // Tameable variants (when game uses separate prefab names)
        ["Wolf_tame"] = ZdoCategory.Tameable,
        ["Boar_piggy"] = ZdoCategory.Tameable,
        ["Lox_calf"] = ZdoCategory.Tameable,

        // Items (ItemDrop)
        ["Wood"] = ZdoCategory.Item,
        ["FineWood"] = ZdoCategory.Item,
        ["RoundLog"] = ZdoCategory.Item,
        ["ElderBark"] = ZdoCategory.Item,
        ["Stone"] = ZdoCategory.Item,
        ["Flint"] = ZdoCategory.Item,
        ["Coal"] = ZdoCategory.Item,
        ["Coins"] = ZdoCategory.Item,
        ["BoneFragments"] = ZdoCategory.Item,
        ["LeatherScraps"] = ZdoCategory.Item,
        ["DeerHide"] = ZdoCategory.Item,
        ["TrollHide"] = ZdoCategory.Item,
        ["WolfPelt"] = ZdoCategory.Item,
        ["LoxPelt"] = ZdoCategory.Item,
        ["Tar"] = ZdoCategory.Item,
        ["Resin"] = ZdoCategory.Item,
        ["Feathers"] = ZdoCategory.Item,
        ["BronzeNails"] = ZdoCategory.Item,
        ["Iron"] = ZdoCategory.Item,
        ["IronNails"] = ZdoCategory.Item,
        ["Silver"] = ZdoCategory.Item,
        ["BlackMetal"] = ZdoCategory.Item,
        ["Bronze"] = ZdoCategory.Item,
        ["Copper"] = ZdoCategory.Item,
        ["Tin"] = ZdoCategory.Item,
        ["Obsidian"] = ZdoCategory.Item,
        ["Crystal"] = ZdoCategory.Item,
        ["Ruby"] = ZdoCategory.Item,
        ["Amber"] = ZdoCategory.Item,
        ["AmberPearl"] = ZdoCategory.Item,
        ["Pearl"] = ZdoCategory.Item,
        ["Honey"] = ZdoCategory.Item,
        ["QueenBee"] = ZdoCategory.Item,
        ["Carrot"] = ZdoCategory.Item,
        ["Turnip"] = ZdoCategory.Item,
        ["Onion"] = ZdoCategory.Item,
        ["Barley"] = ZdoCategory.Item,
        ["Flax"] = ZdoCategory.Item,
        ["LinenThread"] = ZdoCategory.Item,
        ["FreshlyCookedMeat"] = ZdoCategory.Item,

        // Vehicles
        ["Karve"] = ZdoCategory.Vehicle,
        ["Raft"] = ZdoCategory.Vehicle,
        ["VikingShip"] = ZdoCategory.Vehicle,
        ["Cart"] = ZdoCategory.Vehicle,

        // Terrain
        ["_TerrainCompiler"] = ZdoCategory.Terrain,
        ["TerrainModifier"] = ZdoCategory.Terrain,
    };

    private static readonly (string prefix, ZdoCategory cat)[] _prefixes =
    {
        ("arrow_",        ZdoCategory.Projectile),
        ("bolt_",         ZdoCategory.Projectile),
        ("Spear_",        ZdoCategory.Projectile),
        ("Piece_",        ZdoCategory.Structure),
        ("piece_",        ZdoCategory.Structure),
        ("wood_",         ZdoCategory.Structure),     // wood_floor, wood_wall, etc.
        ("stone_",        ZdoCategory.Structure),
        ("iron_",         ZdoCategory.Structure),     // iron gate, etc.
        ("blackmarble_",  ZdoCategory.Structure),
        ("darkwood_",     ZdoCategory.Structure),
    };

    public static ZdoCategory Classify(string? prefabName)
    {
        if (string.IsNullOrEmpty(prefabName)) return ZdoCategory.Other;

        var name = prefabName.EndsWith("(Clone)", StringComparison.Ordinal)
            ? prefabName[..^"(Clone)".Length]
            : prefabName;

        if (_exact.TryGetValue(name, out var cat)) return cat;

        foreach (var (prefix, prefixCat) in _prefixes)
            if (name.StartsWith(prefix, StringComparison.Ordinal))
                return prefixCat;

        return ZdoCategory.Other;
    }
}
