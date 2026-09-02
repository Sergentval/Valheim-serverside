using System;
using HarmonyLib;

namespace ShepherdServer.Patches;

/// <summary>
/// Phase 5.G-server.3 hit-detection diagnostic. Logs every Character.RPC_Damage
/// invocation on the shepherd so we can see if the user's hit RPCs actually
/// route here. Also logs BaseAI.OnDamaged so we can confirm the damage flows
/// to the AI react path.
///
/// 2026-05-02: was missing class-level [HarmonyPatch] — same silent dead-code
/// bug we hit on SpawnAsShepherdPatch. Harmony.PatchAll only scans classes
/// declaring the class-level attribute. Without it, no method-level attribute
/// inside the class is applied. Fixed.
/// </summary>
[HarmonyPatch]
internal static class HitDiag
{
    [HarmonyPatch(typeof(Character))]
    [HarmonyPatch("RPC_Damage")]
    [HarmonyPostfix]
    private static void Character_RPC_Damage_Postfix(Character __instance, long sender, HitData hit)
    {
        try
        {
            if (__instance == null || hit == null) return;
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;

            float dmg = hit.GetTotalDamage();
            string attackerName = "unknown";
            try { if (hit.GetAttacker() != null) attackerName = hit.GetAttacker().name ?? "unknown"; }
            catch { }

            bool isOwner = false;
            try { isOwner = __instance.GetComponent<ZNetView>()?.IsOwner() ?? false; } catch { }

            Plugin.Log?.LogInfo($"[hit-diag] RPC_Damage on '{__instance.name}' dmg={dmg:F1} attacker={attackerName} sender={sender} isOwner={isOwner} hp={__instance.GetHealth():F1}/{__instance.GetMaxHealth():F1}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"HitDiag.RPC_Damage failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(BaseAI))]
    [HarmonyPatch("OnDamaged")]
    [HarmonyPatch(new[] { typeof(float), typeof(Character) })]
    [HarmonyPostfix]
    private static void BaseAI_OnDamaged_Postfix(BaseAI __instance, float damage, Character attacker)
    {
        try
        {
            if (__instance == null) return;
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;
            string attackerName = attacker != null ? attacker.name : "(null)";
            Plugin.Log?.LogInfo($"[hit-diag] BaseAI.OnDamaged on '{__instance.name}' damage={damage:F1} attacker={attackerName}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"HitDiag.OnDamaged failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
