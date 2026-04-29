using System;
using HarmonyLib;

namespace ClientTcpJoin.Patches;

/// <summary>
/// Phase 5.G-server.3 client-side diagnostic. Logs every Character.Damage
/// the player hits — what target, what its owner is, what damage RPC routes
/// to. Lets us tell apart "user not actually swinging" from "swing landed
/// but routed to wrong owner".
/// </summary>
internal static class ClientHitDiag
{
    [HarmonyPatch(typeof(Character))]
    [HarmonyPatch(nameof(Character.Damage))]
    [HarmonyPostfix]
    private static void Character_Damage_Postfix(Character __instance, HitData hit)
    {
        try
        {
            if (__instance == null || hit == null) return;
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;

            var nv = __instance.GetComponent<ZNetView>();
            long owner = nv?.GetZDO()?.GetOwner() ?? 0;
            string zdoId = nv?.GetZDO()?.m_uid.ToString() ?? "(none)";
            float dmg = hit.GetTotalDamage();

            string attackerName = "?";
            try
            {
                var attacker = hit.GetAttacker();
                if (attacker != null) attackerName = attacker.name ?? "?";
            }
            catch { }

            Plugin.Log?.LogInfo($"[client-hit] target='{__instance.name}' zdo={zdoId} owner={owner} dmg={dmg:F1} attacker={attackerName}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ClientHitDiag failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
