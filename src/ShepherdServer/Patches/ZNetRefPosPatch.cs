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
/// Two enforcement points:
///   1. Postfix ZNet.Awake to overwrite m_referencePosition (the field) so
///      SendServerSyncPlayerData broadcasts the correct value to Avledet.
///   2. Postfix ZNet.GetReferencePosition to return the configured value so
///      local ZoneSystem/ZNetScene queries see the pinned position even if
///      something else (e.g. an unforeseen vanilla code path) tries to mutate
///      m_referencePosition behind our back.
///
/// For a single-shepherd MVP a fixed position works; multi-shepherd sharding
/// will later swap this for per-region assignments (Phase 5.4).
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
            Plugin.Log?.LogInfo($"Pinned ZNet.m_referencePosition to {pinned}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ZNetRefPosPatch.Awake failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    [HarmonyPatch(nameof(ZNet.GetReferencePosition))]
    [HarmonyPostfix]
    private static void GetReferencePosition_Postfix(ZNet __instance, ref Vector3 __result)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;
            if (__instance.IsServer()) return;

            __result = new Vector3(cfg.RefPosX, cfg.RefPosY, cfg.RefPosZ);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ZNetRefPosPatch.GetRefPos failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
