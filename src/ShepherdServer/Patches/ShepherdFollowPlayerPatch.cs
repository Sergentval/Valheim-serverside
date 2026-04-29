using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShepherdServer.Patches;

/// <summary>
/// Phase 5.G-server.3 fix: with a fixed shepherd RefPos, when the player
/// moves out of the shepherd's active zones, the shepherd's MonsterAI no
/// longer has a Player target ZDO in range — mobs idle, ignore the player,
/// and damage RPCs effectively do nothing because the shepherd has no
/// authoritative collider state for those mobs the player is interacting
/// with.
///
/// We dynamically chase the nearest Player ZDO with the shepherd's
/// m_referencePosition. ZoneSystem then loads zones around the player,
/// ZNetScene instantiates mobs there, and MonsterAI sees the player in
/// range — attacks land, mobs chase, vanilla parity.
///
/// Single-shepherd MVP: covers wherever one player is. Multi-player or
/// roaming-far cases are Phase 5.4 (sharding).
/// </summary>
[HarmonyPatch(typeof(ZNet))]
internal static class ShepherdFollowPlayerPatch
{
    private static FieldInfo? s_refPosField;
    private static float s_nextScan;
    private static Vector3 s_lastChased;

    private static int s_diagCounter;

    [HarmonyPatch("Update")]
    [HarmonyPostfix]
    private static void Update_Postfix(ZNet __instance)
    {
        try
        {
            var cfg = Plugin.Cfg;
            if (cfg == null || !cfg.Enabled) return;
            if (__instance.IsServer()) return;
            if (Time.time < s_nextScan) return;

            // 2 Hz scan — fast enough to chase the player, light on CPU.
            s_nextScan = Time.time + 0.5f;

            // Diagnostic every 20s: explain why follow-player did/didn't fire.
            bool diag = (++s_diagCounter % 40) == 0;

            // Phase B: prefer the dispatcher's assignment over our own
            // scan. The dispatcher has global knowledge of player <->
            // shepherd assignments and applies hysteresis; the local
            // scan was a single-shepherd fallback that picks "nearest
            // player" with no coordination between multiple shepherds.
            Vector3? target;
            if (ShepherdAssignPatch.HasReceivedAssignment)
            {
                target = ShepherdAssignPatch.LatestTarget;
                if (diag) Plugin.Log?.LogInfo($"[follow-player/diag] using dispatcher assignment {target}");
            }
            else
            {
                // Fallback: local nearest-player scan (only fires before
                // the dispatcher's first ShepherdAssign tick has arrived,
                // or if dispatcher is disabled / Avledet too old).
                target = FindNearestPlayerPos(__instance, diag);
                if (target == null)
                {
                    if (diag) Plugin.Log?.LogInfo("[follow-player/diag] no dispatcher assignment, FindNearestPlayerPos returned null");
                    return;
                }
            }
            Vector3 pos = target.Value;

            if ((pos - s_lastChased).sqrMagnitude < 16f) return;  // < 4m no-op
            s_lastChased = pos;

            s_refPosField ??= AccessTools.Field(typeof(ZNet), "m_referencePosition");
            if (s_refPosField == null) return;
            s_refPosField.SetValue(__instance, pos);

            Plugin.Log?.LogInfo($"[follow-player] shepherd RefPos -> {pos}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"FollowPlayerPatch failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static int s_playerPrefabHash;

    private static FieldInfo? s_playersField;

    private static Vector3? FindNearestPlayerPos(ZNet znet, bool diag = false)
    {
        // Strategy A: ZNet.m_players is the PlayerList broadcast, populated
        // via RPC_PlayerList from the server. Each PlayerInfo carries
        // m_position (only valid when m_publicPosition is true — players
        // opt in via the map-screen "share position" toggle). When usable,
        // this works even when the player has moved outside our active
        // zones, which is exactly what we need for follow-player.
        try
        {
            s_playersField ??= AccessTools.Field(typeof(ZNet), "m_players");
            if (s_playersField != null)
            {
                var list = s_playersField.GetValue(znet) as System.Collections.IList;
                if (list != null)
                {
                    int total = 0, withPos = 0, skippedSelf = 0;
                    Vector3? best = null;
                    float bestSqDist = float.MaxValue;
                    Vector3 myPos = znet.GetReferencePosition();
                    long myUid = Plugin.Cfg?.PinnedUID ?? 0;
                    foreach (var item in list)
                    {
                        total++;
                        if (item is ZNet.PlayerInfo info)
                        {
                            // Skip the shepherd's own entry — otherwise we
                            // pick ourselves (distance = 0) and never move.
                            if (info.m_characterID.UserID == myUid) { skippedSelf++; continue; }

                            if (info.m_publicPosition)
                            {
                                withPos++;
                                float d2 = (info.m_position - myPos).sqrMagnitude;
                                if (d2 < bestSqDist) { bestSqDist = d2; best = info.m_position; }
                            }
                        }
                    }
                    if (diag) Plugin.Log?.LogInfo($"[follow-player/diag] m_players: total={total} skippedSelf={skippedSelf} withPos={withPos} best={best}");
                    if (best.HasValue) return best;
                }
                else if (diag) Plugin.Log?.LogInfo("[follow-player/diag] m_players list is null");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"FindNearest (m_players path) failed: {ex.GetType().Name}: {ex.Message}");
        }

        // Strategy B fallback: scan ZDOs for any Player prefab. Works when
        // the player has shared their position via Player ZDO replication
        // (their Player ZDO is in our shepherd's active zone).
        if (ZDOMan.instance == null) return null;

        // Cache the Player prefab hash on first call
        if (s_playerPrefabHash == 0)
            s_playerPrefabHash = "Player".GetStableHashCode();

        try
        {
            // Pull the m_objectsByID dict via reflection — this is the full
            // ZDO list including Player ZDOs the server has informed us of.
            var byIdField = AccessTools.Field(typeof(ZDOMan), "m_objectsByID");
            var byId = (System.Collections.IDictionary?)byIdField?.GetValue(ZDOMan.instance);
            if (byId == null) return null;

            Vector3? best = null;
            float bestSqDist = float.MaxValue;
            Vector3 myPos = znet.GetReferencePosition();
            int totalZdos = 0, playerZdos = 0;

            foreach (var v in byId.Values)
            {
                totalZdos++;
                if (v is ZDO zdo && zdo.GetPrefab() == s_playerPrefabHash)
                {
                    playerZdos++;
                    // Skip ZDOs we own — that's ourselves (we have no Player,
                    // but in case any get associated)
                    Vector3 p = zdo.GetPosition();
                    float d2 = (p - myPos).sqrMagnitude;
                    if (d2 < bestSqDist)
                    {
                        bestSqDist = d2;
                        best = p;
                    }
                }
            }
            if (diag) Plugin.Log?.LogInfo($"[follow-player/diag] ZDO scan: total={totalZdos} playerZdos={playerZdos} best={best} prefabHash={s_playerPrefabHash}");
            return best;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"FindNearestPlayerPos: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
