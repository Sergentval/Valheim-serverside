using System;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// Phase B: shepherd-side handler for the dispatcher's ShepherdAssign
/// routed RPC. Avledet's Lua dispatcher periodically picks the closest
/// shepherd for each user, computes the centroid of that shepherd's
/// assigned users, and invokes ShepherdAssign(Vector3 target) on the
/// shepherd's UID. We register a ZRoutedRpc handler that stores the
/// target; ShepherdFollowPlayerPatch reads from this state instead of
/// running its own nearest-player scan.
///
/// When the dispatcher decides this shepherd is idle, target is the
/// vanilla "no player" sentinel (1e6, 0, 1e6) and the shepherd parks
/// at world-origin equivalent — minimal CPU until reassigned.
/// </summary>
[HarmonyPatch(typeof(ZNet))]
internal static class ShepherdAssignPatch
{
    // Latest target received from the dispatcher. (1e6, 0, 1e6) means idle.
    public static Vector3 LatestTarget = Vector3.zero;
    public static bool HasReceivedAssignment;
    private static bool s_registered;

    // ZRoutedRpc has no Awake (not a MonoBehaviour) — its instance is
    // created by ZNet's constructor / Awake. Hook ZNet.Start which
    // runs after ZRoutedRpc.instance is populated, then register our
    // routed-RPC handler.
    [HarmonyPatch("Start")]
    [HarmonyPostfix]
    private static void ZNet_Start_Postfix()
    {
        try
        {
            if (s_registered) return;
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;

            var rpc = ZRoutedRpc.instance;
            if (rpc == null)
            {
                Plugin.Log?.LogWarning("ZRoutedRpc.instance is null in ZNet.Start_Postfix — handler not registered.");
                return;
            }

            rpc.Register<Vector3>("ShepherdAssign", OnShepherdAssign);
            s_registered = true;
            Plugin.Log?.LogInfo("Registered routed-RPC handler 'ShepherdAssign'.");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ShepherdAssignPatch register failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void OnShepherdAssign(long sender, Vector3 target)
    {
        try
        {
            LatestTarget = target;
            HasReceivedAssignment = true;
            Plugin.Log?.LogInfo($"[shepherd-assign] received target={target} from sender={sender}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"OnShepherdAssign failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    // Diagnostic: periodically log m_routedRpc.GetUID so we can see what
    // UID the shepherd thinks it has from the routing layer's perspective.
    [HarmonyPatch("Update")]
    [HarmonyPostfix]
    private static void DiagPostfix()
    {
        if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;
        if (Time.time < s_nextUidLog) return;
        s_nextUidLog = Time.time + 30f;

        try
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc != null)
            {
                var midField = AccessTools.Field(typeof(ZRoutedRpc), "m_id");
                long mid = midField != null ? (long)midField.GetValue(rpc) : -1;
                long sessionId = ZDOMan.GetSessionID();
                Plugin.Log?.LogInfo($"[uid-diag] PinnedUID={Plugin.Cfg.PinnedUID} sessionID={sessionId} m_routedRpc.m_id={mid}");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"uid-diag failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static float s_nextUidLog;
}
