using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ServerAuthority.Patches;

[HarmonyPatch(typeof(ZDOMan))]
internal static class DisconnectPatches
{
    private static Config? _config;
    public static void Bind(Config config) => _config = config;

    private static readonly System.Reflection.FieldInfo? _sessionIDField =
        typeof(ZDOMan).GetField("m_sessionID",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic);

    private static long GetServerUid(ZDOMan man)
        => (long)(_sessionIDField?.GetValue(man) ?? 0L);

    /// <summary>
    /// After vanilla cleans up a departing peer's ZDO ownership records, walk all
    /// ZDOs the server is now responsible for and claim those that match our policy.
    ///
    /// Note: vanilla RemovePeer transfers ownership of the peer's ZDOs to the server
    /// already in some Valheim versions. In that case our patch is a robustness pass.
    /// In versions where it does not, our patch is the primary mechanism. Either way
    /// this is the right correctness boundary.
    /// </summary>
    [HarmonyPatch("RemovePeer")]
    [HarmonyPostfix]
    private static void RemovePeer_Postfix()
    {
        try
        {
            if (_config == null || !_config.Enabled) return;
            if (ZDOMan.instance == null) return;

            // Trigger an immediate one-shot scan over all ZDOs the server can see;
            // the periodic sweep would catch this within its interval, but doing it
            // now keeps player-visible behavior crisp on disconnect.
            var serverUid = GetServerUid(ZDOMan.instance);
            var snapshot = SnapshotAllZdos();
            int claimed = 0;
            foreach (var zdo in snapshot)
            {
                if (zdo == null) continue;
                if (zdo.GetOwner() == serverUid) continue;

                int prefabHash = zdo.GetPrefab();
                string? prefabName = ZNetScene.instance?.GetPrefab(prefabHash)?.name;
                var category = Categorizer.Classify(prefabName);
                if (category == ZdoCategory.Player) continue;
                if (!ClaimDecider.ShouldClaim(category, _config)) continue;

                if (OwnershipOps.ClaimForServer(zdo, ClaimSource.Disconnect))
                    claimed++;
            }

            if (claimed > 0)
                Diagnostics.Info($"DisconnectPatch: claimed {claimed} ZDOs after peer removal.");
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError(nameof(RemovePeer_Postfix), ex);
        }
    }

    private static List<ZDO> SnapshotAllZdos()
    {
        var list = new List<ZDO>();
        if (ZDOMan.instance == null) return list;

        // Same access pattern as Sweeper. If direct field is public, swap to a foreach.
        var field = typeof(ZDOMan).GetField("m_objectsByID",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic);
        var dict = field?.GetValue(ZDOMan.instance) as System.Collections.IDictionary;
        if (dict == null) return list;

        foreach (System.Collections.DictionaryEntry e in dict)
            if (e.Value is ZDO z) list.Add(z);
        return list;
    }
}
