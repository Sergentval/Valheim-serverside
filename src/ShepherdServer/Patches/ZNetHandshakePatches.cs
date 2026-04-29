using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// The vanilla client-side handshake (ZNet.RPC_ClientHandshake → SendPeerInfo)
/// hits two problems on a dedicated-server binary forced into client mode:
///
///   1. RPC_ClientHandshake toggles m_connectingDialog / m_passwordDialog
///      gameObjects. On the dedi binary those UI references may be null or
///      throw on access.
///   2. SendPeerInfo unconditionally calls
///      ZSteamMatchmaking.instance.RequestSessionTicket(...), which raises
///      "Steamworks is not initialized" because the dedi server only has
///      Steam GAME-SERVER initialized, not Steam CLIENT.
///
/// We replace RPC_ClientHandshake entirely. We build the PeerInfo ZPackage by
/// hand, write an empty session ticket (Avledet ignores the ticket field since
/// its backend is not OnlineBackendType.Steamworks), and invoke "PeerInfo"
/// directly. This bypasses both the Steam call and the UI dialogs.
/// </summary>
[HarmonyPatch(typeof(ZNet))]
internal static class ZNetHandshakePatches
{
    private const uint NetworkVersion = 36u;

    [HarmonyPatch("RPC_ClientHandshake")]
    [HarmonyPrefix]
    private static bool RPC_ClientHandshake_Prefix(ZNet __instance, ZRpc rpc, bool needPassword, string serverPasswordSalt)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return true;

            Plugin.Log?.LogInfo($"RPC_ClientHandshake hijacked (needPassword={needPassword}).");

            // Cache the salt so anything else expecting it sees a value.
            AccessTools.Field(typeof(ZNet), "m_serverPasswordSalt")
                ?.SetValue(__instance, serverPasswordSalt ?? "");

            string passwordHash = "";
            if (needPassword)
            {
                string password = cfg.Password ?? "";
                if (string.IsNullOrEmpty(password))
                {
                    Plugin.Log?.LogError("Server requested password but ShepherdConfig.Password is empty.");
                    return false;
                }

                MethodInfo? hashMethod = AccessTools.Method(typeof(ZNet), "HashPassword");
                if (hashMethod == null)
                {
                    Plugin.Log?.LogError("ZNet.HashPassword not found via reflection.");
                    return false;
                }
                passwordHash = (string)hashMethod.Invoke(__instance, new object[] { password, serverPasswordSalt ?? "" });
            }

            long uid = ZNet.GetUID();
            // Announce the pinned RefPos to Avledet so it ships us ZDOs in
            // that area — not whatever m_referencePosition happens to be at
            // handshake time (which is (0,0,0) on the dedi binary).
            Vector3 refPos = new Vector3(cfg.RefPosX, cfg.RefPosY, cfg.RefPosZ);
            string playerName = $"Shepherd-{uid:X}";
            string versionString = ReadCurrentVersionString();

            ZPackage pkg = new ZPackage();
            pkg.Write(uid);
            pkg.Write(versionString);
            pkg.Write(NetworkVersion);
            pkg.Write(refPos);
            pkg.Write(playerName);
            pkg.Write(passwordHash);
            pkg.Write(Array.Empty<byte>());  // empty ticket — Avledet skips it on non-Steamworks backend

            Plugin.Log?.LogInfo($"Sending PeerInfo: uid={uid:X} name={playerName} refPos={refPos} hashLen={passwordHash.Length}");
            rpc.Invoke("PeerInfo", pkg);
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"RPC_ClientHandshake_Prefix failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
            return false;  // we already aborted vanilla path; don't double-fault
        }
    }

    private static Vector3 ReadRefPos(ZNet znet)
    {
        FieldInfo? field = AccessTools.Field(typeof(ZNet), "m_referencePosition");
        if (field == null) return Vector3.zero;
        return (Vector3)(field.GetValue(znet) ?? Vector3.zero);
    }

    private static string ReadCurrentVersionString()
    {
        // 'Version' is an internal Valheim struct. Reach it by name and
        // read the static CurrentVersion field, then ToString() it.
        Type? versionType = AccessTools.TypeByName("Version");
        if (versionType == null)
        {
            Plugin.Log?.LogError("Type 'Version' not found via reflection.");
            return "0.0.0";
        }

        PropertyInfo? curProp = AccessTools.Property(versionType, "CurrentVersion");
        if (curProp == null)
        {
            Plugin.Log?.LogError("Version.CurrentVersion property not found.");
            return "0.0.0";
        }

        object? value = curProp.GetValue(null);
        return value?.ToString() ?? "0.0.0";
    }
}
