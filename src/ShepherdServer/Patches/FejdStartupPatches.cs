using System;
using HarmonyLib;

namespace ShepherdServer.Patches;

/// <summary>
/// Harmony patches that hijack the dedicated server's startup networking
/// flow so it connects out to Avledet as a peer instead of listening as
/// a server.
/// </summary>
[HarmonyPatch(typeof(FejdStartup))]
internal static class FejdStartupPatches
{
    /// <summary>
    /// Replace vanilla ParseServerArguments() entirely. Vanilla does:
    ///   - Parse -world / -port / -name / -password from CLI
    ///   - ZNet.SetServer(server: true, ..., world)
    ///   - ZNet.ResetServerHost()
    ///   - SteamManager.SetServerPort(port)
    ///
    /// We replace with the inverse:
    ///   - ZNet.SetServer(server: false, openServer: false, publicServer: false, "", "", null)
    ///   - ZNet.SetServerHost(host, port, OnlineBackendType.Socket)
    ///
    /// Returning false from a Harmony Prefix skips the original method
    /// entirely. We force __result = true so FejdStartup.Awake continues
    /// past the early-return guard.
    /// </summary>
    [HarmonyPatch("ParseServerArguments")]
    [HarmonyPrefix]
    private static bool ParseServerArguments_Prefix(ref bool __result)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled)
            {
                return true;  // run vanilla server-mode setup
            }

            Plugin.Log?.LogInfo("ParseServerArguments hijacked — entering peer/client mode.");

            // Force client mode. Pass null world (no save-load), no password
            // for our own listen socket, no publicly-advertised name.
            ZNet.SetServer(
                server:        false,
                openServer:    false,
                publicServer:  false,
                serverName:    "",
                password:      "",
                world:         null);

            // Use CustomSocket backend — raw TCP, no Steam client APIs.
            // The dedicated server only has Steam *game server* (anonymous)
            // initialized. Steam *client* APIs (used by Steamworks backend)
            // would throw "Steamworks is not initialized" because there's
            // no real Steam client running. CustomSocket bypasses Steam
            // entirely via ZNet.Connect(host, port) with a raw socket.
            ZNet.SetServerHost(
                host:    cfg.AvledetHost,
                port:    cfg.AvledetPort,
                backend: OnlineBackendType.CustomSocket);

            // We need a password to satisfy ZNet's join handshake. Avledet
            // hashes server-side; client hashes locally and compares.
            // ZNet's Connect path picks up m_serverPassword set by SetServer
            // — but SetServer with empty password leaves the field empty.
            // The password the shepherd sends is read elsewhere from
            // m_joinDataPassword or similar. For Phase 5.3 MVP we hardcode;
            // future revision should drive password from config without
            // hashing twice.
            //
            // TODO: confirm exact field name to set the join password
            // and update accordingly. For now we expect Avledet to be
            // configured with the same password as ShepherdConfig.Password.

            Plugin.Log?.LogInfo($"Configured peer-mode connection to {cfg.AvledetHost}:{cfg.AvledetPort}");

            __result = true;  // tell FejdStartup.Awake we set up successfully
            return false;     // skip vanilla ParseServerArguments body
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ParseServerArguments_Prefix failed: {ex.GetType().Name}: {ex.Message}");
            return true;  // fall back to vanilla on error rather than break server
        }
    }
}
