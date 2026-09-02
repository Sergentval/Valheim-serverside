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
    private const float kTargetTimeout = 120f;
    private static FieldInfo? s_field;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ZRpc, object> s_seen = new();

    [HarmonyPatch("Update")]
    [HarmonyPrefix]
    private static void Update_Prefix(ZRpc __instance)
    {
        var cfg = Plugin.Cfg;
        if (cfg == null || !cfg.Enabled) return;
        if (__instance == null) return;
        if (s_seen.TryGetValue(__instance, out _)) return;

        // 2026-05-01: previous version called SetValue(null, 120f) which only
        // works for static fields. ZRpc.m_timeout is an INSTANCE field in
        // vanilla Valheim (per-connection timeout). The static call threw
        // TargetException, the catch swallowed it, the patch effectively
        // did nothing for the entire Apr 29 → May 01 window. Symptom: every
        // 30+s network blip kicked the user with "ZRpc timeout detected".
        try
        {
            var f = s_field ??= AccessTools.Field(typeof(ZRpc), "m_timeout");
            if (f == null)
            {
                Plugin.Log?.LogError("ExtendTimeoutPatch: ZRpc.m_timeout field not found via reflection.");
                s_seen.Add(__instance, BoxedTrue);
                return;
            }

            object? target = f.IsStatic ? null : (object)__instance;
            float prev = (float)(f.GetValue(target) ?? 0f);
            f.SetValue(target, kTargetTimeout);
            Plugin.Log?.LogInfo($"Extended ZRpc timeout {prev:F0}s -> {kTargetTimeout:F0}s (isStatic={f.IsStatic})");
            s_seen.Add(__instance, BoxedTrue);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"ExtendTimeoutPatch failed: {ex.GetType().Name}: {ex.Message}");
            s_seen.Add(__instance, BoxedTrue);
        }
    }

    private static readonly object BoxedTrue = new();
}
