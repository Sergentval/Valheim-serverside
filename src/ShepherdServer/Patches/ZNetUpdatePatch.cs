using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// The dedicated-server build of assembly_valheim.dll has ZNet.UpdateClientConnector()
/// defined but never called from ZNet.Update() — it was stripped at compile time
/// because the dedi binary normally only acts as a server. We need that call site
/// for our peer-mode hijack: Connect(host, port) sets m_serverConnector but
/// without polling, the TCP completion never produces a ZNetPeer.
///
/// This postfix re-introduces the missing poll, only when ShepherdServer is
/// active and ZNet is in client mode.
/// </summary>
[HarmonyPatch(typeof(ZNet))]
internal static class ZNetUpdatePatch
{
    private static MethodInfo? s_updateClientConnector;
    private static FieldInfo? s_serverConnector;
    private static bool s_resolveAttempted;

    private static void EnsureReflectionResolved()
    {
        if (s_resolveAttempted) return;
        s_resolveAttempted = true;

        s_updateClientConnector = AccessTools.Method(typeof(ZNet), "UpdateClientConnector");
        s_serverConnector = AccessTools.Field(typeof(ZNet), "m_serverConnector");

        if (s_updateClientConnector == null)
        {
            Plugin.Log?.LogError("ZNet.UpdateClientConnector not found via reflection — peer-mode connect cannot complete.");
        }
        if (s_serverConnector == null)
        {
            Plugin.Log?.LogError("ZNet.m_serverConnector field not found via reflection.");
        }
    }

    [HarmonyPatch("Update")]
    [HarmonyPostfix]
    private static void Update_Postfix(ZNet __instance)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;

            // Only run on the client-side branch — never disturb a real server.
            if (__instance.IsServer()) return;

            EnsureReflectionResolved();
            if (s_updateClientConnector == null || s_serverConnector == null) return;

            // Skip work when there's no pending connector (steady-state).
            object? connector = s_serverConnector.GetValue(__instance);
            if (connector == null) return;

            s_updateClientConnector.Invoke(__instance, new object[] { Time.deltaTime });
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ZNetUpdatePatch failure: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
