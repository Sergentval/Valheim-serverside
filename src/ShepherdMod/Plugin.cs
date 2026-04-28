using System;
using BepInEx;
using HarmonyLib;
using ShepherdMod.Patches;

namespace ShepherdMod;

/// <summary>
/// ShepherdMod — BepInEx plugin that runs on a vanilla Valheim CLIENT
/// configured as a headless "shepherd" instance. Pairs with Avledet's
/// Phase 5.0 server-side patch (ZDOManager.set_shepherd_uid) to host
/// authoritative MonsterAI / physics / animator simulation for mobs in
/// the world. See docs/PHASE-5-SPEC.md in Sergentval/Avledet-ServerAuthority.
///
/// This plugin only activates on a non-server, non-dedicated client
/// instance. On a vanilla server it no-ops (use the sibling
/// ServerAuthority plugin for server-side ownership instead).
/// </summary>
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid    = "com.sergentval.shepherdmod";
    public const string PluginName    = "ShepherdMod";
    public const string PluginVersion = "0.1.0-scaffold";

    private Harmony? _harmony;
    private Config?  _config;
    private bool _activated;

    private void Awake()
    {
        Diagnostics.Initialize(Logger);
        Diagnostics.Banner(PluginVersion);
        _config = new Config(Config);
    }

    private void Update()
    {
        if (_activated) return;
        if (ZNet.instance == null) return;

        // ShepherdMod is meant for a headless CLIENT instance, not a
        // dedicated server. On a server, no-op (use ServerAuthority instead).
        if (ZNet.instance.IsServer())
        {
            Diagnostics.NoOp("running on a dedicated server — ShepherdMod expects a client. Use ServerAuthority for server-side instead.");
            _activated = true;
            return;
        }

        Activate();
        _activated = true;
    }

    private void Activate()
    {
        if (_config == null || !_config.Enabled)
        {
            Diagnostics.NoOp("plugin disabled via config.");
            return;
        }

        try
        {
            _harmony = new Harmony(PluginGuid);
            StealthPatches.Bind(_config);
            _harmony.PatchAll(typeof(StealthPatches));
            Diagnostics.Info("Harmony patches applied (StealthPatches).");
            Diagnostics.Info("Mob ownership routes through Avledet's set_shepherd_uid — this plugin does not claim mobs itself.");
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError("Activate", ex);
        }
    }
}
