using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// Phase B follow-up. Vanilla spawn loops (SpawnSystem.UpdateSpawning,
/// SpawnArea.UpdateSpawn, CreatureSpawner.UpdateSpawner) all gate on:
///   1. Player.m_localPlayer != null  — fails on shepherd (no Player Character)
///   2. m_nview.IsOwner()              — fails on shepherd because spawn-control
///                                       ZDOs (_ZoneCtrl etc) are owned by Avledet
///                                       (server's UID), not the shepherd
///
/// Without bypass, the shepherd never spawns fresh mobs and the user only
/// sees saved-world creatures from disk. Once those die the world goes
/// quiet — exactly the symptom the user reported.
///
/// Workaround for the duration of each spawn tick:
///   - Substitute Player.m_localPlayer with any networked Player(Clone)
///     the shepherd has in scene (these exist via ZDO replication).
///   - Temporarily claim ownership of the spawner's ZDO so IsOwner()
///     returns true. The vanilla body runs, spawns mobs, then we restore
///     the previous owner. The substitution is synchronous and lasts
///     only for the prefix → vanilla → postfix span — no other code can
///     observe the mutation mid-tick.
///
/// Mobs spawned during this window get owner=ZDOMan.GetSessionID() (the
/// shepherd's pinned UID) which is what we want — Phase 5.0 mob routing
/// kicks in normally.
/// </summary>
internal static class SpawnAsShepherdPatch
{
    private static Player? PickAnyPlayer()
    {
        try
        {
            var all = Player.GetAllPlayers();
            if (all == null || all.Count == 0) return null;
            return all[0];
        }
        catch { return null; }
    }

    private struct State
    {
        public Player? PrevLocalPlayer;
        public long PrevOwner;
        public ZDO? Zdo;
        public bool ChangedOwner;
    }

    private static void Begin(MonoBehaviour spawner, string nviewFieldName, out State state)
    {
        state = new State { PrevLocalPlayer = Player.m_localPlayer };

        if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;

        if (state.PrevLocalPlayer == null)
        {
            Player.m_localPlayer = PickAnyPlayer();
        }

        try
        {
            var f = AccessTools.Field(spawner.GetType(), nviewFieldName);
            var nview = f?.GetValue(spawner) as ZNetView;
            if (nview == null || !nview.IsValid()) return;

            var zdo = nview.GetZDO();
            if (zdo == null) return;

            state.Zdo = zdo;
            state.PrevOwner = zdo.GetOwner();
            long mySessionId = ZDOMan.GetSessionID();
            if (state.PrevOwner != mySessionId)
            {
                zdo.SetOwner(mySessionId);
                state.ChangedOwner = true;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"SpawnAsShepherd Begin failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void End(in State state)
    {
        try
        {
            if (state.ChangedOwner && state.Zdo != null)
            {
                state.Zdo.SetOwner(state.PrevOwner);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"SpawnAsShepherd End failed: {ex.GetType().Name}: {ex.Message}");
        }

        Player.m_localPlayer = state.PrevLocalPlayer;
    }

    [HarmonyPatch(typeof(SpawnSystem), "UpdateSpawning")]
    [HarmonyPrefix]
    private static void SS_Prefix(SpawnSystem __instance, out State __state) => Begin(__instance, "m_nview", out __state);

    [HarmonyPatch(typeof(SpawnSystem), "UpdateSpawning")]
    [HarmonyPostfix]
    private static void SS_Postfix(in State __state) => End(__state);

    [HarmonyPatch(typeof(SpawnArea), "UpdateSpawn")]
    [HarmonyPrefix]
    private static void SA_Prefix(SpawnArea __instance, out State __state) => Begin(__instance, "m_nview", out __state);

    [HarmonyPatch(typeof(SpawnArea), "UpdateSpawn")]
    [HarmonyPostfix]
    private static void SA_Postfix(in State __state) => End(__state);

    [HarmonyPatch(typeof(CreatureSpawner), "UpdateSpawner")]
    [HarmonyPrefix]
    private static void CS_Prefix(CreatureSpawner __instance, out State __state) => Begin(__instance, "m_nview", out __state);

    [HarmonyPatch(typeof(CreatureSpawner), "UpdateSpawner")]
    [HarmonyPostfix]
    private static void CS_Postfix(in State __state) => End(__state);
}
