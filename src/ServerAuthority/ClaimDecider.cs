namespace ServerAuthority;

public static class ClaimDecider
{
    public static bool ShouldClaim(ZdoCategory category, IConfigToggles toggles)
    {
        if (!toggles.Enabled) return false;
        if (category == ZdoCategory.Player) return false;

        return category switch
        {
            ZdoCategory.Mob        => toggles.ClaimMobs,
            ZdoCategory.Item       => toggles.ClaimItems,
            ZdoCategory.Structure  => toggles.ClaimStructures,
            ZdoCategory.Vehicle    => toggles.ClaimVehicles,
            ZdoCategory.Tameable   => toggles.ClaimTameables,
            ZdoCategory.Projectile => toggles.ClaimProjectiles,
            ZdoCategory.Terrain    => toggles.ClaimTerrain,
            ZdoCategory.Other      => toggles.ClaimOther,
            _                      => false,
        };
    }
}
