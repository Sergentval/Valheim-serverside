using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;

namespace ClientTcpJoin.Patches;

/// <summary>
/// 2026-05-01 diagnostic — find which vanilla method(s) are calling
/// ZNetView.ClaimOwnership during combat. The user sees "Im still nto
/// the owner" spam (vanilla's literal log message in `ClaimOwnership`)
/// after hitting a mob. We need to know the exact caller(s) so we can
/// patch them out (or no-op for sticky mob prefabs) instead of
/// guessing.
///
/// Strategy:
///   - Prefix on ZNetView.ClaimOwnership
///   - Capture the immediate caller (frame 1 of stack, skipping our patch)
///   - For each unique caller, log the first 5 fires with full prefab name +
///     a 4-frame stack snippet
///   - After 5 fires per caller, just count silently (avoid log spam)
///
/// Run: drop the rebuilt DLL into the user's BepInEx/plugins, reconnect,
/// fight a Greydwarf for ~30s, send LogOutput.log.
/// </summary>
[HarmonyPatch(typeof(ZNetView))]
internal static class ClaimOwnershipDiag
{
    // Per-caller fire count. Key = caller method full name.
    private static readonly Dictionary<string, int> s_callerCounts = new();
    private const int MAX_LOGS_PER_CALLER = 5;

    [HarmonyPatch("ClaimOwnership")]
    [HarmonyPrefix]
    private static void ClaimOwnership_Prefix(ZNetView __instance)
    {
        var cfg = Plugin.Cfg;
        if (cfg == null || !cfg.Enabled) return;
        if (__instance == null) return;

        try
        {
            // Prefab name of the ZDO whose ownership is being claimed.
            // ZNetView attaches to the prefab GameObject; .name has "(Clone)" suffix.
            string prefabName = __instance.gameObject != null ? __instance.gameObject.name : "(unknown)";

            // Owner before the claim — useful to correlate with "is this
            // the shepherd UID?" / "is this server-sticky?" decisions.
            var zdo = __instance.GetZDO();
            long currentOwner = zdo != null ? zdo.GetOwner() : 0;

            // Walk the stack to find the immediate caller.
            // Frame 0 = this prefix, frame 1 = Harmony glue, frame 2 = vanilla
            // ClaimOwnership body's caller. We capture frames 2-5 to give
            // 4 levels of context.
            var stack = new StackTrace(skipFrames: 2, fNeedFileInfo: false);
            string callerKey = "(none)";
            string stackSummary = "";
            int frames = Math.Min(4, stack.FrameCount);
            for (int i = 0; i < frames; i++)
            {
                var sf = stack.GetFrame(i);
                if (sf == null) continue;
                var m = sf.GetMethod();
                if (m == null) continue;
                string name = $"{m.DeclaringType?.FullName}.{m.Name}";
                if (i == 0) callerKey = name;
                stackSummary += (i == 0 ? "" : " <- ") + name;
            }

            int count = (s_callerCounts.TryGetValue(callerKey, out var c) ? c : 0) + 1;
            s_callerCounts[callerKey] = count;

            if (count <= MAX_LOGS_PER_CALLER)
            {
                Plugin.Log?.LogInfo(
                    $"[claim-diag] #{count} prefab='{prefabName}' currentOwner={currentOwner} stack: {stackSummary}");
            }
            else if (count == MAX_LOGS_PER_CALLER + 1)
            {
                Plugin.Log?.LogInfo($"[claim-diag] (silencing further '{callerKey}' fires after {MAX_LOGS_PER_CALLER})");
            }
        }
        catch (Exception ex)
        {
            // never throw from a prefix — just note it
            Plugin.Log?.LogWarning($"[claim-diag] err: {ex.Message}");
        }
    }
}
