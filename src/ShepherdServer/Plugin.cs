using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ShepherdServer.Patches;

namespace ShepherdServer;

/// <summary>
/// ShepherdServer — converts a vanilla Valheim DEDICATED SERVER binary
/// into a peer/client of an Avledet-ServerAuthority server.
///
/// Why use the dedicated server binary instead of the client:
///   - Server binary already runs headless (no UI / FejdStartup-client path)
///   - Anonymous Steam (no Goldberg / Steam Guard / 2FA)
///   - Same Unity engine, full physics + animator + MonsterAI
///   - We just need to flip its networking role
///
/// Strategy: Harmony-patch FejdStartup.ParseServerArguments to skip vanilla
/// server-mode setup and instead initialize client mode pointing at Avledet.
/// The rest of FejdStartup.Awake runs as the server normally would (headless
/// init, no UI). When ZNet eventually consults m_isServer / m_serverHost it
/// finds client mode and connects out instead of listening.
///
/// Pairs with Avledet's Phase 5.0 m_shepherdUID priority. Once this peer
/// is connected, mob ZDOs route to its UID and vanilla MonsterAI on this
/// process simulates them.
/// </summary>
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid    = "com.sergentval.shepherdserver";
    public const string PluginName    = "ShepherdServer";
    public const string PluginVersion = "0.1.0";

    public static ManualLogSource? Log { get; private set; }
    public static ShepherdConfig? Cfg { get; private set; }

    private Harmony? _harmony;

    private void Awake()
    {
        Log = Logger;
        Cfg = new ShepherdConfig(Config);

        if (!Cfg.Enabled)
        {
            Log.LogInfo("ShepherdServer disabled via config; running as plain dedicated server.");
            return;
        }

        Log.LogInfo($"ShepherdServer v{PluginVersion} loaded — instance={Cfg.ShepherdInstance} pinnedUID={Cfg.PinnedUID} target={Cfg.AvledetHost}:{Cfg.AvledetPort}");

        try
        {
            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(Assembly.GetExecutingAssembly());
            Log.LogInfo("Harmony patches applied (all ShepherdServer.Patches).");

            // 2026-05-01 diag — enumerate every method we successfully patched.
            try
            {
                var methods = Harmony.GetAllPatchedMethods();
                int n = 0;
                foreach (var m in methods)
                {
                    var info = Harmony.GetPatchInfo(m);
                    if (info == null) continue;
                    bool ours = false;
                    foreach (var p in info.Prefixes) if (p.owner == PluginGuid) { ours = true; break; }
                    foreach (var p in info.Postfixes) if (!ours && p.owner == PluginGuid) { ours = true; break; }
                    foreach (var p in info.Transpilers) if (!ours && p.owner == PluginGuid) { ours = true; break; }
                    if (ours)
                    {
                        Log.LogInfo($"[harmony-applied] {m.DeclaringType?.FullName}.{m.Name}");
                        n++;
                    }
                }
                Log.LogInfo($"[harmony-applied] total: {n} method(s) patched by ShepherdServer");
            }
            catch (Exception ex)
            {
                Log.LogWarning($"[harmony-applied] enumeration failed: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            Log.LogError($"ShepherdServer Harmony bind failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}

public sealed class ShepherdConfig
{
    public bool   Enabled         { get; }
    public string AvledetHost     { get; }
    public int    AvledetPort     { get; }
    public string Password        { get; }
    public long   PinnedUID       { get; }
    public int    ShepherdInstance { get; }
    public float  RefPosX         { get; }
    public float  RefPosY         { get; }
    public float  RefPosZ         { get; }

    public ShepherdConfig(ConfigFile cfg)
    {
        Enabled = cfg.Bind(
            section:     "General",
            key:         "Enabled",
            defaultValue: true,
            description: "Master kill-switch. When false the dedicated server runs vanilla — own world, listens for clients normally."
        ).Value;

        AvledetHost = cfg.Bind(
            section:     "Connection",
            key:         "AvledetHost",
            defaultValue: "127.0.0.1",
            description: "IP / hostname of the Avledet server this shepherd connects to."
        ).Value;

        AvledetPort = cfg.Bind(
            section:     "Connection",
            key:         "AvledetPort",
            defaultValue: 27420,
            description: "Port of the Avledet server."
        ).Value;

        Password = cfg.Bind(
            section:     "Connection",
            key:         "Password",
            defaultValue: "secret",
            description: "Password the shepherd uses to authenticate to Avledet."
        ).Value;

        long basePinned = cfg.Bind(
            section:     "Identity",
            key:         "PinnedUID",
            defaultValue: 1234567890123456L,
            description: "Base UID the shepherd announces to Avledet. The actual UID is base + SHEPHERD_INSTANCE (env var, default 1). Avledet's ServerAuthority.lua registers all base+1..base+POOL_SIZE as shepherds."
        ).Value;

        // Phase-A multi-shepherd: each shepherd-vanilla@N.service instance
        // gets a unique UID by adding its instance number to the configured
        // base. Default to instance 1 for backwards compat with the
        // single-shepherd shepherd-vanilla.service unit.
        int instance = 1;
        var instEnv = Environment.GetEnvironmentVariable("SHEPHERD_INSTANCE");
        if (!string.IsNullOrEmpty(instEnv) && int.TryParse(instEnv, out var parsed) && parsed > 0)
            instance = parsed;
        PinnedUID = basePinned + instance;
        ShepherdInstance = instance;

        RefPosX = cfg.Bind(
            section:     "RefPos",
            key:         "X",
            defaultValue: 243.1f,
            description: "Shepherd's reference position X. Determines which zones load on this peer; needs to be near actual mobs for ZNetScene to instantiate them."
        ).Value;

        RefPosY = cfg.Bind(
            section:     "RefPos",
            key:         "Y",
            defaultValue: 31.3f,
            description: "Shepherd's reference position Y."
        ).Value;

        RefPosZ = cfg.Bind(
            section:     "RefPos",
            key:         "Z",
            defaultValue: -666.3f,
            description: "Shepherd's reference position Z."
        ).Value;
    }
}
