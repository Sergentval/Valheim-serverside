using System;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// Game.FixedUpdate() unconditionally calls
///   ZNet.instance.SetReferencePosition(new Vector3(1e6f, 0, 1e6f));
/// every physics tick (vanilla line ~583). In a normal client,
/// Player.Update() overwrites that with the real player's position the
/// next frame, so the sentinel never sticks. But the shepherd has no
/// Player Character — so the 1e6 sentinel pins itself permanently into
/// m_referencePosition, ZoneSystem loads zones around an empty
/// (1000000, 0, 1000000), Avledet ships nothing, ZNetScene instantiates
/// nothing, and the shepherd's MonsterAI never has anything to drive.
///
/// Skip Game.FixedUpdate's reset call when the plugin is active. The
/// shepherd's m_referencePosition is then driven entirely by
/// ShepherdFollowPlayerPatch (initial Awake pinned + per-tick chase of
/// the connected player).
/// </summary>
[HarmonyPatch(typeof(Game))]
internal static class GameFixedUpdateRefPosPatch
{
    [HarmonyPatch("FixedUpdate")]
    [HarmonyPrefix]
    private static bool FixedUpdate_Prefix()
    {
        // Re-implement the load-error check ourselves so we don't lose
        // that safety path, then return false to skip the rest of vanilla
        // FixedUpdate (which is just the SetReferencePosition(1e6) call).
        try
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return true;
            if (ZNet.instance != null && ZNet.instance.IsServer()) return true;

            if (ZNet.m_loadError)
            {
                Game.instance?.Logout();
                Plugin.Log?.LogError("World load failed, exiting without save (Game.FixedUpdate path).");
            }
            // Skip the SetReferencePosition(1e6) — leave m_referencePosition
            // at whatever ShepherdFollowPlayerPatch most recently set it to.
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"GameFixedUpdateRefPosPatch failed: {ex.GetType().Name}: {ex.Message}");
            return true;
        }
    }
}
