using System;
using System.Collections;
using UnityEngine;

namespace ServerAuthority;

internal sealed class Sweeper : MonoBehaviour
{
    private static readonly System.Reflection.FieldInfo? _objectsByIDField =
        typeof(ZDOMan).GetField("m_objectsByID",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic);

    private static System.Collections.IDictionary? GetObjectsByID(ZDOMan man)
        => _objectsByIDField?.GetValue(man) as System.Collections.IDictionary;

    private static readonly System.Reflection.FieldInfo? _sessionIDField =
        typeof(ZDOMan).GetField("m_sessionID",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic);

    private static long GetServerUid(ZDOMan man)
        => (long)(_sessionIDField?.GetValue(man) ?? 0L);

    private Config? _config;

    public void Configure(Config config)
    {
        _config = config;
    }

    private void OnEnable()
    {
        StartCoroutine(SweepLoop());
    }

    private IEnumerator SweepLoop()
    {
        // Wait until ZNet/ZDOMan are ready.
        while (ZNet.instance == null || ZDOMan.instance == null)
            yield return new WaitForSeconds(1f);

        Diagnostics.Info("Sweeper: ready, beginning loop.");

        while (true)
        {
            float interval = _config?.SweepIntervalSeconds ?? 5f;
            yield return new WaitForSeconds(interval);

            try
            {
                RunOneSweep();
                Diagnostics.MaybeEmitSummary();
            }
            catch (Exception ex)
            {
                Diagnostics.Error($"Sweeper outer loop: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    private void RunOneSweep()
    {
        if (_config == null || !_config.Enabled) return;
        if (ZDOMan.instance == null) return;

        int max = _config.SweepMaxClaimsPerTick;
        int claimedThisTick = 0;
        int totalSeen = 0;

        var dict = GetObjectsByID(ZDOMan.instance);
        if (dict == null) return;

        long serverUid = GetServerUid(ZDOMan.instance);

        foreach (DictionaryEntry kvp in dict)
        {
            totalSeen++;
            if (claimedThisTick >= max) break;
            var zdo = kvp.Value as ZDO;
            if (zdo == null) continue;

            try
            {
                if (zdo.GetOwner() == serverUid) continue;

                int prefabHash = zdo.GetPrefab();
                string? prefabName = null;
                if (ZNetScene.instance != null)
                {
                    var go = ZNetScene.instance.GetPrefab(prefabHash);
                    prefabName = go != null ? go.name : null;
                }

                var category = Categorizer.Classify(prefabName);
                if (category == ZdoCategory.Player) continue;
                if (!ClaimDecider.ShouldClaim(category, _config)) continue;

                if (OwnershipOps.ClaimForServer(zdo, ClaimSource.Sweep))
                    claimedThisTick++;
            }
            catch (Exception ex)
            {
                Diagnostics.LogPatchError("Sweeper.PerZdo", ex);
            }
        }

        Diagnostics.RecordBacklog(Math.Max(0, totalSeen - claimedThisTick));
    }
}
