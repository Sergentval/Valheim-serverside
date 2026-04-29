using System;
using System.Reflection;
using HarmonyLib;

namespace ClientTcpJoin.Patches;

/// <summary>
/// Bump ZRpc's idle timeout from the vanilla 30s default to 120s, to
/// survive TCP blips on the user's home ISP. The Avledet+shepherd
/// architecture has been live-proven combat-correct, but the user
/// experienced two ZRpc timeouts during play (11min and 2.5min into
/// sessions) where the server stayed perfectly healthy throughout.
/// Both signatures match a transient network stall, not server
/// pressure. With 120s, a 30-second TCP pause anywhere in the path
/// no longer kills the connection.
///
/// Vanilla SetLongTimeout already supports 90s as an option (used
/// during loading screens etc); we go a bit further. The shepherd
/// process keeps using vanilla timeout because it doesn't load this
/// plugin.
/// </summary>
[HarmonyPatch(typeof(ZRpc))]
internal static class ExtendTimeoutPatch
{
    private static bool s_done;

    [HarmonyPatch("Update")]
    [HarmonyPrefix]
    private static void Update_Prefix()
    {
        if (s_done) return;
        var cfg = Plugin.Cfg;
        if (cfg == null || !cfg.Enabled) return;

        try
        {
            var f = AccessTools.Field(typeof(ZRpc), "m_timeout");
            if (f != null)
            {
                f.SetValue(null, 120f);
                Plugin.Log?.LogInfo("Extended ZRpc timeout from 30s -> 120s.");
                s_done = true;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ExtendTimeoutPatch failed: {ex.GetType().Name}: {ex.Message}");
            s_done = true; // don't spam on every Update tick
        }
    }
}
