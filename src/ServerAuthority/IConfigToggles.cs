namespace ServerAuthority;

public interface IConfigToggles
{
    bool Enabled { get; }
    bool ClaimMobs { get; }
    bool ClaimItems { get; }
    bool ClaimStructures { get; }
    bool ClaimVehicles { get; }
    bool ClaimTameables { get; }
    bool ClaimProjectiles { get; }
    bool ClaimTerrain { get; }
    bool ClaimOther { get; }
}
