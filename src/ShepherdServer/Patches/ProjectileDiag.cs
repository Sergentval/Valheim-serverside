using System;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// 2026-05-01 v2 diagnostic — Greydwarf throw projectiles freeze on the
/// user's screen. We see Greydwarf_throw_projectile ZDOs accumulate on
/// avledet (count rises and stays stuck = no expiration = no impact = no
/// movement). Hypothesis: vanilla Projectile.Setup either bails on
/// IsServer()=false (shepherd is technically a "client" peer of avledet)
/// or doesn't write velocity to the ZDO so non-owners can't interpolate.
///
/// Avoids hooking FixedUpdate (caused IL Compile Error in v1 — Harmony
/// transpilation of Unity's lifecycle methods is fragile). Just hooks
/// Awake (component init) and Setup (velocity application). Combined with
/// avledet's prefab-sweep ZDO count we can tell:
///   - Awake fires + Setup fires + ZDOs accumulate stuck → owner isn't
///     simulating physics or ZSyncTransform isn't replicating
///   - Awake fires + Setup never fires → vanilla bailing before Setup
///   - Awake never fires → projectile prefab not instantiated on shepherd
/// </summary>
[HarmonyPatch]
internal static class ProjectileDiag
{
    private static int s_awakeCount;
    private static int s_setupCount;

    [HarmonyPatch(typeof(Projectile), "Awake")]
    [HarmonyPostfix]
    private static void Awake_Postfix(Projectile __instance)
    {
        s_awakeCount++;
        try
        {
            string name = __instance != null ? __instance.name : "(null)";
            var nview = __instance != null ? __instance.GetComponent<ZNetView>() : null;
            bool isValid = nview != null && nview.IsValid();
            bool isOwner = isValid && nview!.IsOwner();
            var zdo = isValid ? nview!.GetZDO() : null;
            long owner = zdo != null ? zdo.GetOwner() : -1;
            long sessionId = ZDOMan.GetSessionID();
            Vector3 pos = __instance != null && __instance.transform != null
                ? __instance.transform.position : Vector3.zero;
            Plugin.Log?.LogInfo(
                $"[projectile-diag] Awake#{s_awakeCount} '{name}' isValid={isValid} isOwner={isOwner} "
                + $"owner={owner} mySession={sessionId} pos={pos}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[projectile-diag] Awake err: {ex.Message}");
        }
    }

    // 2026-05-01: PREFIX — force shepherd ownership on the projectile ZDO
    // BEFORE vanilla Setup runs. Vanilla's Setup has an internal IsOwner()
    // check that gates `rigidbody.velocity = velocity` and `zdo.Set("vel", ...)`.
    // On the shepherd, the projectile's freshly-created ZDO has owner =
    // some-other-UID (970768939 observed live — likely a hash of attacker
    // Greydwarf's char ID) instead of our shepherd UID. Without this
    // bypass the projectile freezes in mid-air with no velocity applied
    // to its Rigidbody and no velocity persisted to the ZDO for non-owner
    // interpolation. Same pattern as SpawnAsShepherdPatch.
    [HarmonyPatch(typeof(Projectile), "Setup")]
    [HarmonyPrefix]
    private static void Setup_Prefix(Projectile __instance)
    {
        if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;
        if (__instance == null) return;
        try
        {
            var nview = __instance.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid()) return;
            var zdo = nview.GetZDO();
            if (zdo == null) return;
            long mySession = ZDOMan.GetSessionID();
            if (zdo.GetOwner() != mySession)
            {
                zdo.SetOwner(mySession);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[projectile-diag] Setup_Prefix err: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(Projectile), "Setup")]
    [HarmonyPostfix]
    private static void Setup_Postfix(Projectile __instance, Character owner, Vector3 velocity, float hitNoise, HitData hitData, ItemDrop.ItemData item)
    {
        s_setupCount++;
        try
        {
            string name = __instance != null ? __instance.name : "(null)";
            string ownerName = owner != null ? owner.name : "(null)";
            var nview = __instance != null ? __instance.GetComponent<ZNetView>() : null;
            bool isOwner = nview != null && nview.IsValid() && nview.IsOwner();
            // Read what vanilla wrote into the ZDO — that's what would
            // replicate to non-owners for trajectory interpolation.
            var zdo = nview != null && nview.IsValid() ? nview.GetZDO() : null;
            Vector3 zdoVel = zdo != null ? zdo.GetVec3("vel", Vector3.zero) : Vector3.zero;
            Plugin.Log?.LogInfo(
                $"[projectile-diag] Setup#{s_setupCount} '{name}' attacker={ownerName} "
                + $"requestedVel={velocity} mag={velocity.magnitude:F2} "
                + $"isOwner={isOwner} zdoVel={zdoVel}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[projectile-diag] Setup err: {ex.Message}");
        }
    }
}
