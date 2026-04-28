using BepInEx.Configuration;

namespace ShepherdMod;

/// <summary>
/// ShepherdMod configuration. The shepherd is a vanilla Valheim client
/// running headless that authenticates to an Avledet+ServerAuthority server
/// and serves as the authoritative mob owner via Phase 5.0's
/// <c>ZDOManager:set_shepherd_uid</c> mechanism.
///
/// Phase 5.2 MVP scope:
///   - Hide the shepherd's player avatar (no render, no audio, no UI noise)
///   - Disable input handling (the shepherd never moves on its own input)
///   - Optionally: keep the shepherd avatar in motion to follow a player
///     so loaded zones overlap active gameplay
/// Mob ownership routing is handled SERVER-SIDE by Avledet's Phase 5.0
/// patch — this plugin doesn't claim mobs itself.
/// </summary>
public sealed class Config
{
    public bool   Enabled               { get; }
    public bool   HideAvatarVisual      { get; }
    public bool   DisableAudio          { get; }
    public bool   DisableInput          { get; }
    public string FollowPlayerName      { get; }

    public Config(ConfigFile cfg)
    {
        Enabled = cfg.Bind(
            section:     "General",
            key:         "Enabled",
            defaultValue: true,
            description: "Master kill-switch. When false, the plugin no-ops (vanilla client behavior).").Value;

        HideAvatarVisual = cfg.Bind(
            section:     "Stealth",
            key:         "HideAvatarVisual",
            defaultValue: true,
            description: "Disable the shepherd's player-avatar mesh + name plate so other peers don't see a 'ghost player' wandering in their world.").Value;

        DisableAudio = cfg.Bind(
            section:     "Stealth",
            key:         "DisableAudio",
            defaultValue: true,
            description: "Mute the shepherd's local Unity AudioListener (no point in rendering audio for a headless server-side instance).").Value;

        DisableInput = cfg.Bind(
            section:     "Stealth",
            key:         "DisableInput",
            defaultValue: true,
            description: "Block keyboard/mouse input dispatch on the shepherd's avatar so stray events don't move it.").Value;

        FollowPlayerName = cfg.Bind(
            section:     "Movement",
            key:         "FollowPlayerName",
            defaultValue: "",
            description: "If non-empty, the shepherd's avatar teleports to this player's position each tick (loads their active zones for mob simulation). Empty = stay at world spawn (single-zone shepherd, MVP scope).").Value;
    }
}
