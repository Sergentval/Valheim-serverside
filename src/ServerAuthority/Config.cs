using BepInEx.Configuration;

namespace ServerAuthority;

internal sealed class Config : IConfigToggles
{
    private readonly ConfigEntry<bool>  _enabled;
    private readonly ConfigEntry<float> _sweepIntervalRaw;
    private readonly ConfigEntry<int>   _sweepMaxRaw;
    private readonly ConfigEntry<bool>  _debug;

    private readonly ConfigEntry<bool> _mobs;
    private readonly ConfigEntry<bool> _items;
    private readonly ConfigEntry<bool> _structures;
    private readonly ConfigEntry<bool> _vehicles;
    private readonly ConfigEntry<bool> _tameables;
    private readonly ConfigEntry<bool> _projectiles;
    private readonly ConfigEntry<bool> _terrain;
    private readonly ConfigEntry<bool> _other;

    public Config(ConfigFile file)
    {
        _enabled = file.Bind("General", "enabled", true,
            "Master kill switch. When false, all patches and the sweep become runtime no-ops "
            + "(patches stay registered with Harmony — we cannot un-apply at runtime — but they "
            + "return early). Hot-reload: takes effect on the next call site / next sweep tick.");

        _sweepIntervalRaw = file.Bind("General", "sweep_interval_seconds", 5f,
            "How often (seconds) to run the recovery sweep. Clamped to [0.5, 60].");

        _sweepMaxRaw = file.Bind("General", "sweep_max_claims_per_tick", 50,
            "Maximum ZDOs claimed per sweep tick. Clamped to [1, 1000].");

        _debug = file.Bind("General", "debug_log", false,
            "Verbose per-claim logging plus 5-min telemetry summary. Off by default.");

        _mobs        = file.Bind("Categories", "claim_mobs",        true, "Claim mob/creature ZDOs.");
        _items       = file.Bind("Categories", "claim_items",       true, "Claim dropped item ZDOs.");
        _structures  = file.Bind("Categories", "claim_structures",  true, "Claim placed structure ZDOs.");
        _vehicles    = file.Bind("Categories", "claim_vehicles",    true, "Claim vehicle ZDOs (boats, carts).");
        _tameables   = file.Bind("Categories", "claim_tameables",   true, "Claim tameable ZDOs.");
        _projectiles = file.Bind("Categories", "claim_projectiles", true, "Claim projectile ZDOs.");
        _terrain     = file.Bind("Categories", "claim_terrain",     true, "Claim terrain modification ZDOs.");
        _other       = file.Bind("Categories", "claim_other",       true, "Fallback: claim ZDOs that don't match a known category.");

        // Clamp on load and on change.
        ClampSweepIfNeeded();
        ClampMaxIfNeeded();
        _sweepIntervalRaw.SettingChanged += (_, _) => ClampSweepIfNeeded();
        _sweepMaxRaw.SettingChanged      += (_, _) => ClampMaxIfNeeded();
        _debug.SettingChanged            += (_, _) => Diagnostics.SetDebug(_debug.Value);
        Diagnostics.SetDebug(_debug.Value);
    }

    private void ClampSweepIfNeeded()
    {
        var clamped = Clamping.ClampFloat(_sweepIntervalRaw.Value, 0.5f, 60f);
        if (clamped != _sweepIntervalRaw.Value)
        {
            Diagnostics.Warn($"[Config] sweep_interval_seconds={_sweepIntervalRaw.Value} outside [0.5,60], clamped to {clamped}");
            _sweepIntervalRaw.Value = clamped;
        }
    }

    private void ClampMaxIfNeeded()
    {
        var clamped = Clamping.ClampInt(_sweepMaxRaw.Value, 1, 1000);
        if (clamped != _sweepMaxRaw.Value)
        {
            Diagnostics.Warn($"[Config] sweep_max_claims_per_tick={_sweepMaxRaw.Value} outside [1,1000], clamped to {clamped}");
            _sweepMaxRaw.Value = clamped;
        }
    }

    public bool  Enabled            => _enabled.Value;
    public float SweepIntervalSeconds => _sweepIntervalRaw.Value;
    public int   SweepMaxClaimsPerTick => _sweepMaxRaw.Value;

    public bool ClaimMobs        => _mobs.Value;
    public bool ClaimItems       => _items.Value;
    public bool ClaimStructures  => _structures.Value;
    public bool ClaimVehicles    => _vehicles.Value;
    public bool ClaimTameables   => _tameables.Value;
    public bool ClaimProjectiles => _projectiles.Value;
    public bool ClaimTerrain     => _terrain.Value;
    public bool ClaimOther       => _other.Value;
}
