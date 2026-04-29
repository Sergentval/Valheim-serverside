using System;
using HarmonyLib;

namespace ShepherdServer.Patches;

/// <summary>
/// Vanilla ZDOMan.GetSessionID() returns a per-process random long
/// (Utils.GenerateUID()). For Phase 5.0 ownership routing in Avledet, the
/// shepherd's UID must be deterministic and known to Avledet up-front so
/// mob ZDOs can be assigned via m_shepherdUID.
///
/// We Harmony-prefix GetSessionID to return ShepherdConfig.PinnedUID. This
/// affects every call site (PeerInfo handshake, ZDO ownership comparisons,
/// portal owner, etc.), all of which want the same identity.
/// </summary>
[HarmonyPatch(typeof(ZDOMan))]
internal static class ZDOManUidPatch
{
    [HarmonyPatch(nameof(ZDOMan.GetSessionID))]
    [HarmonyPrefix]
    private static bool GetSessionID_Prefix(ref long __result)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return true;

            __result = cfg.PinnedUID;
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ZDOManUidPatch failed: {ex.GetType().Name}: {ex.Message}");
            return true;
        }
    }
}
