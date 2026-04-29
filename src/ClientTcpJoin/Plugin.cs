using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ClientTcpJoin.Patches;

namespace ClientTcpJoin;

/// <summary>
/// Tiny client-side companion to ShepherdServer + Avledet.
///
/// Vanilla Valheim's "Join IP" UI hardcodes OnlineBackendType.Steamworks
/// when calling ZNet.SetServerHost — meaning every IP-join goes through
/// Steam P2P relay. Avledet (with experimental-tcp: true) listens on raw
/// TCP via OnlineBackendType.CustomSocket instead, so vanilla clients
/// can never reach it from the menu.
///
/// This plugin Harmony-prefixes ZNet.SetServerHost. When the target host
/// matches the configured Avledet endpoint, it swaps the backend to
/// CustomSocket so the existing Join-IP flow lands on Avledet's TCP
/// listener. Other servers (real Steam servers, vanilla dedi) are left
/// untouched, so this plugin doesn't break normal multiplayer.
///
/// Drop the built ClientTcpJoin.dll into your local
///   <Valheim install>/BepInEx/plugins/
/// then Join IP at the configured endpoint.
/// </summary>
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid    = "com.sergentval.clienttcpjoin";
    public const string PluginName    = "ClientTcpJoin";
    public const string PluginVersion = "0.1.0";

    public static ManualLogSource? Log { get; private set; }
    public static ClientTcpJoinConfig? Cfg { get; private set; }

    private Harmony? _harmony;

    private void Awake()
    {
        Log = Logger;
        Cfg = new ClientTcpJoinConfig(Config);

        if (!Cfg.Enabled)
        {
            Log.LogInfo("ClientTcpJoin disabled via config.");
            return;
        }

        Log.LogInfo($"ClientTcpJoin v{PluginVersion} loaded — host={Cfg.AvledetHost} port={Cfg.AvledetPort}");

        try
        {
            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(Assembly.GetExecutingAssembly());
            Log.LogInfo("Harmony patches applied (ClientTcpJoin).");
        }
        catch (Exception ex)
        {
            Log.LogError($"ClientTcpJoin Harmony bind failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}

public sealed class ClientTcpJoinConfig
{
    public bool   Enabled     { get; }
    public string AvledetHost { get; }
    public int    AvledetPort { get; }

    public ClientTcpJoinConfig(ConfigFile cfg)
    {
        Enabled = cfg.Bind(
            section:     "General",
            key:         "Enabled",
            defaultValue: true,
            description: "Master toggle. When false, vanilla Join IP behaviour is restored."
        ).Value;

        AvledetHost = cfg.Bind(
            section:     "Connection",
            key:         "AvledetHost",
            defaultValue: "51.178.25.173",
            description: "Avledet server IP. When you Join IP at this address, the plugin forces the CustomSocket (TCP) backend."
        ).Value;

        AvledetPort = cfg.Bind(
            section:     "Connection",
            key:         "AvledetPort",
            defaultValue: 27420,
            description: "Avledet server TCP port. Set this together with AvledetHost."
        ).Value;
    }
}
