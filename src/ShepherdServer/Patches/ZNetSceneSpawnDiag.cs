using System;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// Phase 5.G-server.3 diagnostic: confirm ZNetScene exists in the
/// dedi-server scene and that its Update tick fires + creates objects.
/// </summary>
[HarmonyPatch(typeof(ZNetScene))]
internal static class ZNetSceneSpawnDiag
{
    private static int s_createCount;
    private static int s_mobCreateCount;
    private static float s_nextLogTime;
    private static bool s_awakeLogged;
    private static bool s_updateLogged;

    [HarmonyPatch("Awake")]
    [HarmonyPostfix]
    private static void Awake_Postfix()
    {
        if (s_awakeLogged) return;
        s_awakeLogged = true;
        Plugin.Log?.LogInfo("[spawn-diag] ZNetScene.Awake fired");
    }

    [HarmonyPatch("Update")]
    [HarmonyPostfix]
    private static void Update_Postfix()
    {
        if (Time.time < s_nextLogTime) return;
        s_nextLogTime = Time.time + 5f;
        Vector3 refPos = ZNet.instance != null ? ZNet.instance.GetReferencePosition() : Vector3.zero;
        Plugin.Log?.LogInfo($"[spawn-diag] tick: created={s_createCount} mobs={s_mobCreateCount} refPos={refPos}");
        if (!s_updateLogged)
        {
            s_updateLogged = true;
            Plugin.Log?.LogInfo("[spawn-diag] ZNetScene.Update is firing");
        }
    }

    [HarmonyPatch("CreateObject")]
    [HarmonyPostfix]
    private static void CreateObject_Postfix(GameObject? __result)
    {
        if (__result == null) return;

        s_createCount++;

        // 2026-05-01 deep-diag: log first occurrence of every unique prefab
        // name. Confirms whether _ZoneCtrl, SpawnArea, CreatureSpawner, etc
        // ever appear among the things ZNetScene actually instantiates.
        try
        {
            string n = __result.name ?? "";
            // strip "(Clone)" suffix Unity appends to instantiated prefabs
            int idx = n.IndexOf('(');
            if (idx > 0) n = n.Substring(0, idx);
            if (!string.IsNullOrEmpty(n) && s_seenPrefabs.Add(n))
            {
                bool hasSpawnSystem = __result.GetComponent<SpawnSystem>() != null;
                bool hasSpawnArea = __result.GetComponent<SpawnArea>() != null;
                bool hasCreatureSpawner = __result.GetComponent<CreatureSpawner>() != null;
                bool hasMonsterAI = __result.GetComponent<MonsterAI>() != null;
                if (hasSpawnSystem || hasSpawnArea || hasCreatureSpawner || hasMonsterAI ||
                    n.Contains("ZoneCtrl") || n.Contains("Spawn") || n.Contains("Greyling") ||
                    n.Contains("Boar") || n.Contains("Deer") || n.Contains("Neck"))
                {
                    Plugin.Log?.LogInfo($"[spawn-diag] first-of-kind: '{n}' SS={hasSpawnSystem} SA={hasSpawnArea} CS={hasCreatureSpawner} MA={hasMonsterAI}");
                }
            }
        }
        catch { /* swallow */ }

        if (__result.GetComponent<MonsterAI>() != null)
        {
            s_mobCreateCount++;
            Plugin.Log?.LogInfo($"[spawn-diag] mob spawned: {__result.name} at {__result.transform.position}");
            if (s_trackedMob == null)
            {
                s_trackedMob = __result;
                s_trackedInitialPos = __result.transform.position;
                s_trackedLastPos = s_trackedInitialPos;
            }
        }
    }

    private static readonly System.Collections.Generic.HashSet<string> s_seenPrefabs = new();

    [HarmonyPatch("Update")]
    [HarmonyPostfix]
    private static void Update_TrackMob_Postfix()
    {
        if (Time.time < s_nextMoveLog) return;
        s_nextMoveLog = Time.time + 10f;

        // Phase 5.G-server.3: count Player Characters on shepherd. Mobs'
        // MonsterAI iterates Character.s_characters / .Instances to find
        // targets — without a Player here, mobs ignore the user.
        int playerCount = 0;
        string playerSample = "";
        try
        {
            foreach (var c in Character.GetAllCharacters())
            {
                if (c == null || !c.IsPlayer()) continue;
                playerCount++;
                if (string.IsNullOrEmpty(playerSample))
                {
                    var t = c.transform;
                    playerSample = $"{c.name}@({t.position.x:F1},{t.position.y:F1},{t.position.z:F1})";
                }
            }
        }
        catch (Exception ex)
        {
            playerSample = $"err:{ex.Message}";
        }

        int aiCount = BaseAI.Instances.Count;
        int updateCount = MonoUpdaters.UpdateCount;
        int moved = 0, stationary = 0;
        float maxDelta = 0f;
        string sample = "(none)";

        foreach (var ai in BaseAI.Instances)
        {
            if (ai is BaseAI bai && bai != null)
            {
                Transform? t = bai.transform;
                if (t == null) continue;
                Vector3 pos = t.position;
                int hash = bai.GetInstanceID();
                if (s_lastByInstance.TryGetValue(hash, out var prev))
                {
                    float d = (pos - prev).magnitude;
                    if (d > 0.01f) { moved++; if (d > maxDelta) { maxDelta = d; sample = $"{bai.name}@({pos.x:F1},{pos.y:F1},{pos.z:F1}) Δ={d:F2}m"; } }
                    else stationary++;
                }
                s_lastByInstance[hash] = pos;
            }
        }

        Plugin.Log?.LogInfo(
            $"[move-diag] BaseAI={aiCount} moved={moved} stationary={stationary} maxStep={maxDelta:F2}m sample={sample} Players={playerCount}({playerSample}) UpdateCount={updateCount}");
    }

    private static readonly System.Collections.Generic.Dictionary<int, Vector3> s_lastByInstance = new();

    private static GameObject? s_trackedMob;
    private static Vector3 s_trackedInitialPos;
    private static Vector3 s_trackedLastPos;
    private static float   s_nextMoveLog;

    [HarmonyPatch("CreateDestroyObjects")]
    [HarmonyPostfix]
    private static void CreateDestroyObjects_Postfix(ZNetScene __instance)
    {
        if (s_createCount > 0) return;
        if (Time.time < 12f) return;
        if (Time.time < s_nextCreateDestroyLog) return;
        s_nextCreateDestroyLog = Time.time + 5f;

        int zdoCount = ZDOMan.instance != null ? ZDOMan.instance.NrOfObjects() : -1;
        Vector3 refPos = ZNet.instance != null ? ZNet.instance.GetReferencePosition() : Vector3.zero;

        // peek inside the temp lists from CreateDestroyObjects via reflection
        int nearCount = -1, distantCount = -1;
        try
        {
            var nearField   = AccessTools.Field(typeof(ZNetScene), "m_tempCurrentObjects");
            var distantField= AccessTools.Field(typeof(ZNetScene), "m_tempCurrentDistantObjects");
            var near    = (System.Collections.IList?)nearField?.GetValue(__instance);
            var distant = (System.Collections.IList?)distantField?.GetValue(__instance);
            nearCount    = near?.Count ?? -1;
            distantCount = distant?.Count ?? -1;
        }
        catch { }

        // peek inside m_namedPrefabs to see if we have prefabs to spawn at all
        int prefabCount = -1;
        try
        {
            var prefabsField = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");
            var prefabs = (System.Collections.IDictionary?)prefabsField?.GetValue(__instance);
            prefabCount = prefabs?.Count ?? -1;
        }
        catch { }

        // Sample where the ZDOs actually live by sector so we can compare to
        // refPos's zone. Only do this scan once.
        string zdoSample = "";
        if (!s_zdoSectorSampled && zdoCount > 0)
        {
            s_zdoSectorSampled = true;
            try
            {
                var byIdField = AccessTools.Field(typeof(ZDOMan), "m_objectsByID");
                var byId = (System.Collections.IDictionary?)byIdField?.GetValue(ZDOMan.instance);
                if (byId != null)
                {
                    int total = 0;
                    var sectorCounts = new System.Collections.Generic.Dictionary<Vector2i, int>();
                    foreach (var v in byId.Values)
                    {
                        if (v is ZDO zdo)
                        {
                            total++;
                            var sect = ZoneSystem.GetZone(zdo.GetPosition());
                            sectorCounts[sect] = sectorCounts.TryGetValue(sect, out var c) ? c + 1 : 1;
                            if (total > 20000) break;
                        }
                    }
                    var refSect = ZoneSystem.GetZone(refPos);
                    int inRefSect = sectorCounts.TryGetValue(refSect, out var c2) ? c2 : 0;
                    var top3 = "";
                    int n = 0;
                    foreach (var kv in System.Linq.Enumerable.OrderByDescending(sectorCounts, kv => kv.Value))
                    {
                        top3 += $" ({kv.Key.x},{kv.Key.y})={kv.Value}";
                        if (++n >= 5) break;
                    }
                    zdoSample = $" zdoTotal={total} refSect=({refSect.x},{refSect.y}) inRefSect={inRefSect} top5:{top3}";
                }
            }
            catch (Exception ex)
            {
                zdoSample = $" zdoSample-err: {ex.Message}";
            }
        }

        Plugin.Log?.LogInfo($"[spawn-diag] still 0 created. zdoMan={zdoCount} sectorNear={nearCount} sectorDistant={distantCount} namedPrefabs={prefabCount} refPos={refPos}{zdoSample}");
    }

    private static float s_nextCreateDestroyLog;
    private static bool  s_zdoSectorSampled;
}
