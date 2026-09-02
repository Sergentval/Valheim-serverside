using System;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// 2026-05-02 diagnostic — user reports killed Necks don't drop loot and
/// their bodies stay around (don't despawn into ragdolls). Need to see if
/// vanilla Character.OnDeath / CharacterDrop.OnDeath / CharacterDrop.GenerateDropList
/// actually fire on the shepherd, what `IsOwner` returns at each stage, and
/// whether the drop-spawn loop runs.
///
/// Suspicion mirrors the Projectile.Setup bug: vanilla code is gated on
/// IsOwner, the mob's ZDO has the wrong owner UID at the moment of death
/// (some hash other than the shepherd's session ID), so the drop logic
/// is silently skipped. If confirmed, fix is a Setup-style Prefix that
/// forces shepherd ownership before vanilla OnDeath runs.
/// </summary>
[HarmonyPatch]
internal static class DropDiag
{
    [HarmonyPatch(typeof(Character), "OnDeath")]
    [HarmonyPostfix]
    private static void Character_OnDeath_Postfix(Character __instance)
    {
        try
        {
            if (__instance == null) return;
            string name = __instance.name;
            var nview = __instance.GetComponent<ZNetView>();
            bool isValid = nview != null && nview.IsValid();
            bool isOwner = isValid && nview!.IsOwner();
            long owner = isValid ? nview!.GetZDO().GetOwner() : -1;
            long mySession = ZDOMan.GetSessionID();
            Vector3 pos = __instance.transform != null ? __instance.transform.position : Vector3.zero;
            bool hasDrop = __instance.GetComponent<CharacterDrop>() != null;
            Plugin.Log?.LogInfo(
                $"[drop-diag] Character.OnDeath '{name}' pos={pos} isValid={isValid} isOwner={isOwner} "
                + $"owner={owner} mySession={mySession} hasCharacterDrop={hasDrop}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[drop-diag] Character.OnDeath err: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(CharacterDrop), "OnDeath")]
    [HarmonyPostfix]
    private static void CharacterDrop_OnDeath_Postfix(CharacterDrop __instance)
    {
        try
        {
            if (__instance == null) return;
            string name = __instance.name;
            var nview = __instance.GetComponent<ZNetView>();
            bool isOwner = nview != null && nview.IsValid() && nview.IsOwner();
            int dropCount = __instance.m_drops != null ? __instance.m_drops.Count : -1;
            Plugin.Log?.LogInfo(
                $"[drop-diag] CharacterDrop.OnDeath '{name}' isOwner={isOwner} configuredDrops={dropCount}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[drop-diag] CharacterDrop.OnDeath err: {ex.Message}");
        }
    }

    // 2026-05-02: ragdoll spawns (Neck_Ragdoll=1 in Avledet sweep) but no
    // NeckTail / Trophy. Hook the inner Drop / GenerateDropList / DropItems
    // methods to find where vanilla bails. Different vanilla versions name
    // these differently — try `GenerateDropList` and `DropItems` (post-Mistlands).
    [HarmonyPatch(typeof(CharacterDrop), "GenerateDropList")]
    [HarmonyPostfix]
    private static void GenerateDropList_Postfix(CharacterDrop __instance, System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<GameObject, int>> __result)
    {
        try
        {
            string name = __instance != null ? __instance.name : "(null)";
            int generated = __result != null ? __result.Count : -1;
            string sample = "";
            if (__result != null)
            {
                int n = 0;
                foreach (var kv in __result)
                {
                    if (kv.Key == null) continue;
                    sample += $" {kv.Key.name}x{kv.Value}";
                    if (++n >= 5) break;
                }
            }
            Plugin.Log?.LogInfo($"[drop-diag] GenerateDropList '{name}' generated={generated}{sample}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[drop-diag] GenerateDropList err: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(CharacterDrop), "DropItems")]
    [HarmonyPostfix]
    private static void DropItems_Postfix(CharacterDrop __instance, System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<GameObject, int>> drops, Vector3 centerPos, float dropArea)
    {
        try
        {
            string name = __instance != null ? __instance.name : "(null)";
            int total = 0;
            string sample = "";
            if (drops != null)
            {
                int n = 0;
                foreach (var kv in drops)
                {
                    total += kv.Value;
                    if (kv.Key != null && n < 5)
                    {
                        sample += $" {kv.Key.name}x{kv.Value}";
                        n++;
                    }
                }
            }
            Plugin.Log?.LogInfo($"[drop-diag] DropItems '{name}' totalSpawned={total} center={centerPos} area={dropArea}{sample}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[drop-diag] DropItems err: {ex.Message}");
        }
    }
}
