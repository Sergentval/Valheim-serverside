using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// The shepherd has no Player character pinning ZNet.m_referencePosition, so it
/// stays at (0,0,0). ZoneSystem and ZNetScene use that point to decide which
/// zones to load and which ZDOs to instantiate as Unity GameObjects. The server
/// (Avledet) ALSO uses our last-broadcast refPos via SendServerSyncPlayerData
/// to decide which ZDOs to ship us. With it at origin we never get vanilla
/// MonsterAI on the actual mobs (they live in far-away zones).
///
/// Awake-time postfix overwrites m_referencePosition (the field) once at
/// startup so SendServerSyncPlayerData announces a useful value to Avledet
/// before any other path populates it. After that we rely on
/// ShepherdFollowPlayerPatch to dynamically update the field as the user
/// moves.
///
/// CRITICAL: do NOT postfix GetReferencePosition. Earlier we did, and it
/// pinned the shepherd's local view (ZoneSystem zone loading, ZNetScene
/// instantiation) to the config default forever — even after follow-player
/// updated the m_referencePosition field. ZoneSystem/ZNetScene call
/// GetReferencePosition() and get the pinned value, so they never load
/// zones around the user's actual position. Symptom: shepherd's MonsterAI
/// never sees the user's Player Character (ZDOs not instantiated locally),
/// mobs ignore them, hits don't land. Read the field directly via the
/// vanilla getter so it tracks follow-player.
/// </summary>
[HarmonyPatch(typeof(ZNet))]
internal static class ZNetRefPosPatch
{
    private static FieldInfo? s_refPosField;

    [HarmonyPatch("Awake")]
    [HarmonyPostfix]
    private static void Awake_Postfix(ZNet __instance)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;

            s_refPosField ??= AccessTools.Field(typeof(ZNet), "m_referencePosition");
            if (s_refPosField == null)
            {
                Plugin.Log?.LogError("ZNet.m_referencePosition field not found.");
                return;
            }

            var pinned = new Vector3(cfg.RefPosX, cfg.RefPosY, cfg.RefPosZ);
            s_refPosField.SetValue(__instance, pinned);
            Plugin.Log?.LogInfo($"Pinned ZNet.m_referencePosition to {pinned} (initial; follow-player will track player from here)");

            // Phase B: ensure m_routedRpc.SetUID(GetSessionID()) ran. On
            // shep#N>1 the vanilla call (line ~303 of ZNet.Awake) may
            // have been skipped because ZSteamMatchmaking.Initialize() or
            // a similar Steam-touching init threw an exception inside
            // Awake (Steam IPC is per-uid, second instance can't fully
            // init). Without SetUID, m_routedRpc.m_id stays 0, so any
            // routed RPC sent to the shepherd's pinned UID is silently
            // dropped because m_targetPeerID != m_id.
            var routedRpcField = AccessTools.Field(typeof(ZNet), "m_routedRpc");
            var routedRpc = routedRpcField?.GetValue(__instance) as ZRoutedRpc;
            if (routedRpc != null)
            {
                long sid = ZDOMan.GetSessionID();
                routedRpc.SetUID(sid);
                Plugin.Log?.LogInfo($"Forced ZRoutedRpc.SetUID({sid}) (covers Steam-init-skip path).");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ZNetRefPosPatch.Awake failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
