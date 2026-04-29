using System;
using HarmonyLib;

namespace ClientTcpJoin.Patches;

/// <summary>
/// Phase 5.G-server.5 + B side-effect mitigation.
///
/// Avledet rejects any fresh creature ZDO uploaded by a non-shepherd
/// peer (m_destroySendList path in RPC_ZDOData) — that's the architecture's
/// shepherd-only-spawn authority. But vanilla Valheim clients still RUN
/// their local spawn loops (SpawnSystem, SpawnArea, CreatureSpawner) and
/// upload new creature ZDOs every couple of seconds. Each one is then
/// rejected and broadcast as Destroy back to the originator.
///
/// In a busy biome with many spawn points, this 2× round-trip can swamp
/// the user's ZRpc.Update loop and the 30s ping watchdog times out the
/// connection. Confirmed live: user got 'ZRpc timeout detected' after
/// ~2 minutes of dense spawning + ownership-transfer attempts.
///
/// Real fix: stop the user's client from EVER creating fresh creature
/// ZDOs. The shepherd's instance of these same spawn loops keeps
/// running normally (ShepherdServer doesn't load this plugin), so the
/// shepherd is the sole source of new mobs. The user just receives
/// shepherd-spawned ZDOs via normal ZDO replication — no rejection
/// traffic, no destroy storm.
///
/// Three vanilla hooks cover all spawn sources (mob-class):
///   - SpawnSystem.UpdateSpawning (open-world ambient spawns)
///   - SpawnArea.UpdateSpawn (Greydwarf nests, troll caves, etc)
///   - CreatureSpawner.UpdateSpawner (static dungeon/world creatures)
/// </summary>
[HarmonyPatch]
internal static class SuppressSpawnPatch
{
    private static bool ShouldSuppress()
    {
        var cfg = Plugin.Cfg;
        return cfg != null && cfg.Enabled;
    }

    [HarmonyPatch(typeof(SpawnSystem), "UpdateSpawning")]
    [HarmonyPrefix]
    private static bool SpawnSystem_UpdateSpawning_Prefix() => !ShouldSuppress();

    [HarmonyPatch(typeof(SpawnArea), "UpdateSpawn")]
    [HarmonyPrefix]
    private static bool SpawnArea_UpdateSpawn_Prefix() => !ShouldSuppress();

    [HarmonyPatch(typeof(CreatureSpawner), "UpdateSpawner")]
    [HarmonyPrefix]
    private static bool CreatureSpawner_UpdateSpawner_Prefix() => !ShouldSuppress();
}
