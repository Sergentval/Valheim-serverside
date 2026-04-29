using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ClientTcpJoin.Patches;

/// <summary>
/// Same root cause as the dedi-server-side ZNetUpdatePatch in
/// ShepherdServer: the client's ZNet.Update() does NOT call
/// UpdateClientConnector(deltaTime) — verified at IL level on the same
/// 0.221.12 build. So when SetServerHost wires up a ZConnector2 (for the
/// CustomSocket backend), nothing polls it and the TCP completion never
/// becomes a ZNetPeer. Result: vanilla client connects (TCP succeeds),
/// receives Avledet's per-second pings, but its OnNewConnection is never
/// invoked, so it never sends "ServerHandshake" and the join hangs at
/// "Connecting...".
///
/// We re-introduce the missing poll via a Harmony postfix on ZNet.Update,
/// guarded so it only fires in client mode and only when the backend is
/// CustomSocket — Steam-relay joins to other servers stay vanilla.
/// </summary>
[HarmonyPatch(typeof(ZNet))]
internal static class ZNetUpdateConnectorPatch
{
    private static MethodInfo? s_updateClientConnector;
    private static FieldInfo?  s_serverConnector;
    private static bool s_resolveAttempted;
    private static bool s_loggedFire;

    private static void Resolve()
    {
        if (s_resolveAttempted) return;
        s_resolveAttempted = true;

        s_updateClientConnector = AccessTools.Method(typeof(ZNet), "UpdateClientConnector");
        s_serverConnector       = AccessTools.Field(typeof(ZNet), "m_serverConnector");

        if (s_updateClientConnector == null)
            Plugin.Log?.LogError("ZNet.UpdateClientConnector not found via reflection.");
        if (s_serverConnector == null)
            Plugin.Log?.LogError("ZNet.m_serverConnector field not found via reflection.");
    }

    [HarmonyPatch("Update")]
    [HarmonyPostfix]
    private static void Update_Postfix(ZNet __instance)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;

            // Only ever drive this for client mode, never on a server build.
            if (__instance.IsServer()) return;

            // Only when CustomSocket is selected — vanilla Steam relay paths
            // already work and we don't want to perturb them.
            if (ZNet.m_onlineBackend != OnlineBackendType.CustomSocket) return;

            Resolve();
            if (s_updateClientConnector == null || s_serverConnector == null) return;

            // Skip when no connector is pending (steady-state — already a peer
            // or never started a connect).
            object? connector = s_serverConnector.GetValue(__instance);
            if (connector == null) return;

            if (!s_loggedFire)
            {
                s_loggedFire = true;
                Plugin.Log?.LogInfo("Driving ZNet.UpdateClientConnector (vanilla Update doesn't call it on this build).");
            }

            s_updateClientConnector.Invoke(__instance, new object[] { Time.deltaTime });
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ZNetUpdateConnectorPatch failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
