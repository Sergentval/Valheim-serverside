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
[HarmonyPatch(typeof(FejdStartup))]
internal static class SkipSteamInitPatch
{
    [HarmonyPatch("AwakeSteam")]
    [HarmonyPrefix]
    private static bool AwakeSteam_Prefix(ref bool __result)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return true;

            Plugin.Log?.LogInfo("Skipping FejdStartup.AwakeSteam (shepherd uses TCP CustomSocket, doesn't need Steam game-server init).");
            __result = true;
            return false;  // skip vanilla body
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"SkipSteamInitPatch failed: {ex.GetType().Name}: {ex.Message}");
            return true;
        }
    }
}
