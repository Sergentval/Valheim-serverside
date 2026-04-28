using System;
using HarmonyLib;
using UnityEngine;

namespace ShepherdMod.Patches;

/// <summary>
/// Patches that make the shepherd's vanilla client invisible to other peers
/// and silent locally. The shepherd's avatar still exists (vanilla zone
/// streaming requires a player position) but renders nothing, plays no
/// audio, and ignores input.
///
/// Phase 5.2 MVP — these are stubs. Concrete patch targets:
///   - <c>Player.Awake</c> on the local player → disable Visual children, hide nameplate
///   - <c>AudioListener</c> in the scene → mute volume
///   - <c>Player.Update</c> input dispatch → bail out before reading inputs
/// Wire each up incrementally after the headless client setup (Phase 5.1)
/// confirms which Unity components actually load in batchmode.
/// </summary>
[HarmonyPatch(typeof(Player))]
internal static class StealthPatches
{
    private static Config? _config;
    public static void Bind(Config config) => _config = config;

    /// <summary>
    /// On local-player Awake, hide the visual mesh and silence audio if
    /// the corresponding config flags are enabled. Stub: only logs for now.
    /// </summary>
    [HarmonyPatch("Awake")]
    [HarmonyPostfix]
    private static void Awake_Postfix(Player __instance)
    {
        try
        {
            if (_config == null || !_config.Enabled) return;
            if (Player.m_localPlayer != __instance) return;

            Diagnostics.Info($"Player.Awake on local shepherd avatar (instance={__instance.GetInstanceID()})");

            // TODO Phase 5.2 (real implementation):
            //   - Find the visual GameObject child and SetActive(false)
            //   - Locate AudioListener and set volume = 0
            //   - Disable name plate / health bar / hand colliders so other
            //     peers see nothing rendered for the shepherd
            // These are deferred until Phase 5.1 lets us inspect what
            // Unity actually loads in `-batchmode -nographics`.
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError(nameof(Awake_Postfix), ex);
        }
    }
}
