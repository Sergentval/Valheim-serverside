using System;
using HarmonyLib;

namespace ShepherdServer.Patches;

/// <summary>
/// Bump ZoneSystem.m_activeArea from vanilla 1 (3×3 zones = ~192m wide)
/// to 2 (5×5 zones = ~320m wide) on the shepherd. This gives:
///   - More zones loaded → more SpawnSystem _ZoneCtrl ZDOs ticking → more mobs spawned
///   - Larger active area for ZNetScene → more mobs instantiated locally
///   - User sees mobs up to ~120m before they despawn, vs ~64m in vanilla
///
/// Tradeoff: ~3× the heightmap memory and ZDO simulation cost on the
/// shepherd. Since the user explicitly said RAM isn't a concern, this
/// is a free win for spawn density.
///
/// Per docs/MULTI-SHEPHERD.md "Tunables to push the limit": m_activeArea=2
/// is the recommended first knob.
/// </summary>
[HarmonyPatch(typeof(ZoneSystem))]
internal static class WiderActiveAreaPatch
{
    [HarmonyPatch("Awake")]
    [HarmonyPostfix]
    private static void Awake_Postfix(ZoneSystem __instance)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;

            int prev = __instance.m_activeArea;
            __instance.m_activeArea = 2;
            Plugin.Log?.LogInfo($"Bumped ZoneSystem.m_activeArea {prev} -> 2 (5x5 zones, ~320m wide)");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"WiderActiveAreaPatch failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
