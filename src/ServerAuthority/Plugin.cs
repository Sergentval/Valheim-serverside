using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using ServerAuthority.Patches;

namespace ServerAuthority;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid    = "com.sergentval.serverauthority";
    public const string PluginName    = "ServerAuthority";
    public const string PluginVersion = "0.1.0";

    private Harmony? _harmony;
    private Config?  _config;
    private GameObject? _sweeperHost;
    private bool _activated;

    private void Awake()
    {
        Diagnostics.Initialize(Logger);
        Diagnostics.Banner(PluginVersion);

        _config = new Config(Config);
        Diagnostics.ConfigDump(_config, _config.SweepIntervalSeconds, _config.SweepMaxClaimsPerTick);

        // Defer activation until ZNet decides our role. We can't know IsServer() until ZNet.Awake
        // has run on this process. We poll on Update.
    }

    private void Update()
    {
        if (_activated) return;
        if (ZNet.instance == null) return;

        // ZNet.instance is up — decide whether to activate.
        bool isServer = ZNet.instance.IsServer();
        if (!isServer)
        {
            Diagnostics.NoOp("not a server, plugin is a no-op on this instance.");
            _activated = true;
            return;
        }

        Activate();
        _activated = true;
    }

    private void Activate()
    {
        if (_config == null) return;

        try
        {
            _harmony = new Harmony(PluginGuid);
            CreationPatches.Bind(_config);
            DisconnectPatches.Bind(_config);
            _harmony.PatchAll(typeof(CreationPatches));
            _harmony.PatchAll(typeof(DisconnectPatches));
            Diagnostics.Info("Harmony patches applied.");
        }
        catch (Exception ex)
        {
            Diagnostics.Error($"Failed to apply patches: {ex.GetType().Name}: {ex.Message}");
            // Continue; sweep can still provide degraded service.
        }

        try
        {
            _sweeperHost = new GameObject("ServerAuthority.Sweeper");
            DontDestroyOnLoad(_sweeperHost);
            var sweeper = _sweeperHost.AddComponent<Sweeper>();
            sweeper.Configure(_config);
            Diagnostics.Info("Sweeper started.");
        }
        catch (Exception ex)
        {
            Diagnostics.Error($"Failed to start sweeper: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void OnDestroy()
    {
        try { _harmony?.UnpatchSelf(); } catch { /* ignore */ }
        if (_sweeperHost != null) Destroy(_sweeperHost);
    }
}
