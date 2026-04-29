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

            // FejdStartup.JoinServer (line ~1537) calls
            //   ZNet.SetServerHost(endPoint.ToString(), serverJoin.m_port, Steamworks)
            // where endPoint.ToString() yields "ADDR:PORT" — note the host arg
            // already contains a colon-port suffix. Other call sites pass the
            // bare address. Normalise by stripping a trailing ":PORT" before
            // comparing against AvledetHost.
            string normalised = StripPortSuffix(host);

            if (string.Equals(normalised, cfg.AvledetHost, StringComparison.OrdinalIgnoreCase)
                && port == cfg.AvledetPort)
            {
                if (backend != OnlineBackendType.CustomSocket)
                {
                    Plugin.Log?.LogInfo($"Swapping backend {backend} -> CustomSocket for host='{host}' port={port} (normalised='{normalised}')");
                    backend = OnlineBackendType.CustomSocket;
                    // Strip the embedded ":port" so ZNet.ClientConnect doesn't
                    // build "ADDR:PORT:PORT" later when it concatenates host
                    // with port.
                    host = normalised;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"SetServerHost_Prefix failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static string StripPortSuffix(string host)
    {
        if (string.IsNullOrEmpty(host)) return host;

        // IPv6 addresses use brackets: "[::1]:1234". Skip those — vanilla
        // dedi-IP joins are always IPv4 today.
        int colon = host.LastIndexOf(':');
        if (colon <= 0 || colon != host.IndexOf(':')) return host;
        if (int.TryParse(host.Substring(colon + 1), out _))
            return host.Substring(0, colon);
        return host;
    }
}
