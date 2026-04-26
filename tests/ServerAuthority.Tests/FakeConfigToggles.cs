using ServerAuthority;

namespace ServerAuthority.Tests;

internal sealed class FakeConfigToggles : IConfigToggles
{
    public bool Enabled { get; init; } = true;
    public bool ClaimMobs { get; init; } = true;
    public bool ClaimItems { get; init; } = true;
    public bool ClaimStructures { get; init; } = true;
    public bool ClaimVehicles { get; init; } = true;
    public bool ClaimTameables { get; init; } = true;
    public bool ClaimProjectiles { get; init; } = true;
    public bool ClaimTerrain { get; init; } = true;
    public bool ClaimOther { get; init; } = true;

    public static FakeConfigToggles AllOn() => new();

    public static FakeConfigToggles AllOff() => new()
    {
        Enabled = false,
        ClaimMobs = false,
        ClaimItems = false,
        ClaimStructures = false,
        ClaimVehicles = false,
        ClaimTameables = false,
        ClaimProjectiles = false,
        ClaimTerrain = false,
        ClaimOther = false,
    };
}
