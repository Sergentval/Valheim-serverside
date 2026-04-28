using System;
using HarmonyLib;
using UnityEngine;

namespace ShepherdMod.Patches;

/// <summary>
/// Patches that make the shepherd's vanilla client invisible to other peers
/// and silent locally. The shepherd's avatar still exists (vanilla zone
/// streaming + mob simulation require a player position) but renders
/// nothing, plays no audio, and ignores input.
///
/// The patches target Player rather than Character so they only affect
/// the shepherd's own avatar — other players streaming through the
/// shepherd's view are still visible normally.
/// </summary>
internal static class StealthPatches
{
    private static Config? _config;
    public static void Bind(Config config) => _config = config;

    /// <summary>
    /// On local-player Awake: disable Renderer components (mesh invisible
    /// to other peers via the standard Unity rendering path) and mute the
    /// global AudioListener if the config flags allow it.
    /// </summary>
    [HarmonyPatch(typeof(Player), "Awake")]
    [HarmonyPostfix]
    private static void Player_Awake_Postfix(Player __instance)
    {
        try
        {
            if (_config == null || !_config.Enabled) return;
            if (Player.m_localPlayer != __instance) return;

            if (_config.HideAvatarVisual)
            {
                // Disable Renderer components on every child of the player.
                // Keeps colliders / Rigidbody / ZNetView active (needed for
                // vanilla zone streaming + mob spatial queries) but no
                // visible mesh appears on other peers' clients.
                var renderers = __instance.GetComponentsInChildren<Renderer>(includeInactive: true);
                foreach (var r in renderers) r.enabled = false;
                Diagnostics.Info($"hid {renderers.Length} Renderer(s) on shepherd avatar");
            }

            if (_config.DisableAudio)
            {
                // Global audio mute. Cheap; affects all sound on the
                // shepherd's local Unity instance (we never want any
                // audio from a headless server-side process).
                AudioListener.volume = 0f;
                Diagnostics.Info("AudioListener.volume set to 0");
            }
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError(nameof(Player_Awake_Postfix), ex);
        }
    }

    /// <summary>
    /// Block all input on the shepherd's avatar. Player.TakeInput is the
    /// gate vanilla checks before reading any keyboard / mouse / gamepad
    /// state into the avatar. Returning false from a Prefix skips the
    /// original method entirely and forces __result = false so all
    /// downstream input branches no-op.
    /// </summary>
    [HarmonyPatch(typeof(Player), "TakeInput")]
    [HarmonyPrefix]
    private static bool Player_TakeInput_Prefix(ref bool __result)
    {
        try
        {
            if (_config == null || !_config.Enabled || !_config.DisableInput)
                return true;   // run vanilla normally

            __result = false;  // shepherd never takes input
            return false;      // skip vanilla TakeInput body
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError(nameof(Player_TakeInput_Prefix), ex);
            return true;       // on error, fall back to vanilla rather than break the player
        }
    }
}
