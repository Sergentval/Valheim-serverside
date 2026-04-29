using System;
using HarmonyLib;

namespace ClientTcpJoin.Patches;

/// <summary>
/// FejdStartup.JoinServer (and the Join-IP path) call:
///   ZNet.SetServerHost(host, port, OnlineBackendType.Steamworks);
/// hardcoding Steam relay. Avledet listens on raw TCP via CustomSocket
/// (experimental-tcp: true), so the vanilla UI flow never reaches it.
///
/// This prefix swaps Steamworks -> CustomSocket when the target host:port
/// matches the configured Avledet endpoint. Anything else — Steam-real
/// servers, vanilla dedi — keeps Steamworks and works normally.
/// </summary>
[HarmonyPatch(typeof(ZNet))]
internal static class ZNetSetServerHostPatch
{
    [HarmonyPatch(nameof(ZNet.SetServerHost), typeof(string), typeof(int), typeof(OnlineBackendType))]
    [HarmonyPrefix]
    private static void SetServerHost_Prefix(ref string host, ref int port, ref OnlineBackendType backend)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;

            // Only flip when the user is targeting OUR Avledet endpoint.
            // Match host case-insensitively (DNS, IPv4) and exact port.
            if (string.Equals(host, cfg.AvledetHost, StringComparison.OrdinalIgnoreCase)
                && port == cfg.AvledetPort)
            {
                if (backend != OnlineBackendType.CustomSocket)
                {
                    Plugin.Log?.LogInfo($"Swapping backend Steamworks -> CustomSocket for {host}:{port}");
                    backend = OnlineBackendType.CustomSocket;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"SetServerHost_Prefix failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
