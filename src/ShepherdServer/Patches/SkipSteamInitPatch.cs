using System;
using HarmonyLib;

namespace ShepherdServer.Patches;

/// <summary>
/// Steam's libsteam_api uses /dev/shm + a UID-keyed IPC socket for
/// inter-process state. Two vanilla Valheim dedi-server processes
/// running as the same user can't both initialize Steam game-server —
/// the second one's GameServer.Init() returns false, FejdStartup hits
/// "Awake of network backend failed", and the process exits.
///
/// systemd's TemporaryFileSystem=/dev/shm gives per-instance shm but
/// Steam still uses something else for the cross-process lock (we
/// verified per-instance /dev/shm is in place yet Steam still failed).
///
/// The shepherd connects via OnlineBackendType.CustomSocket (TCP) and
/// never needs Steamworks for the data path. Force AwakeSteam to
/// return true and skip the InitializeSteam call entirely. Other code
/// that touches Steam APIs is gated by m_onlineBackend == Steamworks
/// or by IsServer() so it won't fire on the shepherd.
/// </summary>
[HarmonyPatch]
internal static class SkipSteamInitPatch
{
    [HarmonyPatch(typeof(FejdStartup), "AwakeSteam")]
    [HarmonyPrefix]
    private static bool FejdStartup_AwakeSteam_Prefix(ref bool __result)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return true;

            Plugin.Log?.LogInfo("Skipping FejdStartup.AwakeSteam (shepherd uses TCP CustomSocket, doesn't need Steam game-server init).");
            __result = true;
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"SkipSteamInitPatch FejdStartup failed: {ex.GetType().Name}: {ex.Message}");
            return true;
        }
    }

    // ZNet.Awake also calls SteamManager.Initialize(), and bails out (early
    // return) if it fails — meaning m_routedRpc.SetUID(ZDOMan.GetSessionID())
    // at line ~303 of ZNet.Awake never runs. That leaves the shepherd's
    // ZRoutedRpc.m_id at 0, so any routed RPC sent to its actual UID hits
    // the m_targetPeerID == m_id check and is silently dropped (since
    // 1234567890123458 != 0). Result: shepherd never receives Avledet's
    // ShepherdAssign messages even though the routed-RPC handler is
    // registered.
    //
    // Force SteamManager.Initialize to return true. Other code paths that
    // need real Steam state (matchmaking, GameServer.SetProduct, etc) are
    // gated by m_onlineBackend == Steamworks or by IsServer(), so they
    // don't fire on a CustomSocket-mode shepherd.
    [HarmonyPatch(typeof(SteamManager), "Initialize")]
    [HarmonyPrefix]
    private static bool SteamManager_Initialize_Prefix(ref bool __result)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return true;

            // Set the static initialized flag if it exists, so other
            // code that checks SteamManager.s_EverInialized doesn't
            // complain (best-effort; the shepherd doesn't depend on
            // Steam APIs at runtime).
            try
            {
                var initField = AccessTools.Field(typeof(SteamManager), "s_EverInialized");
                initField?.SetValue(null, true);
            }
            catch { }

            Plugin.Log?.LogInfo("Skipping SteamManager.Initialize (shepherd uses TCP CustomSocket).");
            __result = true;
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"SkipSteamInitPatch SteamManager failed: {ex.GetType().Name}: {ex.Message}");
            return true;
        }
    }
}
