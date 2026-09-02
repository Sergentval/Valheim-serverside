using System;
using HarmonyLib;

namespace ShepherdServer.Patches;

/// <summary>
/// 2026-05-02. Mobs die on the shepherd (we see RPC_Damage hp→0,
/// CharacterDrop.OnDeath isOwner=True, configuredDrops=2 in [drop-diag]),
/// but no loot ZDOs ever appear in Avledet's ZDO list — count stays flat
/// across kills. User sees corpses with no items spilled.
///
/// Hypothesis (mirrors SpawnAsShepherdPatch + ProjectileDiag.Setup_Prefix):
/// vanilla CharacterDrop.OnDeath has internal gates that bail silently:
///   1. Player.m_localPlayer != null  — null on shepherd by default
///   2. m_nview.IsOwner()              — passes (shepherd owns the mob)
///
/// The IsOwner check passes (we logged isOwner=True). So gate 1 is the
/// likely culprit. Same fix pattern: substitute Player.m_localPlayer with
/// any networked Player(Clone) the shepherd has in scene for the duration
/// of OnDeath, then restore.
///
/// If this fix is correct, NeckTail / Trophy_Neck etc. ZDOs will start
/// appearing in Avledet's ZDO sweep and the user will see loot on the
/// ground next to the corpse.
/// </summary>
[HarmonyPatch]
internal static class DropAsShepherdPatch
{
    private struct State
    {
        public Player? PrevLocalPlayer;
    }

    private static Player? PickAnyPlayer()
    {
        try
        {
            var all = Player.GetAllPlayers();
            if (all == null || all.Count == 0) return null;
            return all[0];
        }
        catch { return null; }
    }

    [HarmonyPatch(typeof(CharacterDrop), "OnDeath")]
    [HarmonyPrefix]
    private static void OnDeath_Prefix(CharacterDrop __instance, out State __state)
    {
        __state = new State { PrevLocalPlayer = Player.m_localPlayer };
        if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;
        if (__state.PrevLocalPlayer == null)
        {
            Player.m_localPlayer = PickAnyPlayer();
        }
    }

    [HarmonyPatch(typeof(CharacterDrop), "OnDeath")]
    [HarmonyPostfix]
    private static void OnDeath_Postfix(in State __state)
    {
        // Always restore — even if Cfg.Enabled flipped mid-call.
        Player.m_localPlayer = __state.PrevLocalPlayer;
    }

    // Some vanilla branches gate via Character.OnDeath itself (e.g. m_drops
    // is invoked there, plus death effects, ragdoll spawn). Cover that too
    // with the same substitute/restore pair so anything that needs a
    // local-player reference during the death sequence finds one.
    [HarmonyPatch(typeof(Character), "OnDeath")]
    [HarmonyPrefix]
    private static void Char_OnDeath_Prefix(Character __instance, out State __state)
    {
        __state = new State { PrevLocalPlayer = Player.m_localPlayer };
        if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;
        if (__state.PrevLocalPlayer == null)
        {
            Player.m_localPlayer = PickAnyPlayer();
        }
    }

    [HarmonyPatch(typeof(Character), "OnDeath")]
    [HarmonyPostfix]
    private static void Char_OnDeath_Postfix(in State __state)
    {
        Player.m_localPlayer = __state.PrevLocalPlayer;
    }

    // 2026-05-02: drop-diag shows GenerateDropList runs and returns valid
    // entries (e.g. NeckTailx1) but DropItems is NEVER invoked. Some
    // condition inside vanilla CharacterDrop.OnDeath gates the call. Don't
    // try to find the gate — just force-call DropItems ourselves in our
    // Postfix when vanilla skipped it. We track per-instance to avoid
    // double-spawning if a future vanilla version starts calling DropItems.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CharacterDrop, object> s_vanillaDroppedThisTick = new();
    private static readonly object s_marker = new();
    private static System.Reflection.MethodInfo? s_genListMI;
    private static System.Reflection.MethodInfo? s_dropItemsMI;
    private static System.Reflection.FieldInfo? s_dropAreaFI;

    [HarmonyPatch(typeof(CharacterDrop), "DropItems")]
    [HarmonyPrefix]
    private static void Mark_DropItems_Fired(CharacterDrop __instance)
    {
        if (__instance != null) s_vanillaDroppedThisTick.AddOrUpdate(__instance, s_marker);
    }

    [HarmonyPatch(typeof(CharacterDrop), "OnDeath")]
    [HarmonyPostfix]
    private static void Force_DropItems_If_Vanilla_Skipped(CharacterDrop __instance)
    {
        if (Plugin.Cfg == null || !Plugin.Cfg.Enabled) return;
        if (__instance == null) return;

        if (s_vanillaDroppedThisTick.TryGetValue(__instance, out _))
        {
            // vanilla already invoked DropItems — don't double-spawn
            s_vanillaDroppedThisTick.Remove(__instance);
            return;
        }

        try
        {
            var nview = __instance.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid() || !nview.IsOwner()) return;

            s_genListMI ??= AccessTools.Method(typeof(CharacterDrop), "GenerateDropList");
            s_dropItemsMI ??= AccessTools.Method(typeof(CharacterDrop), "DropItems");
            s_dropAreaFI ??= AccessTools.Field(typeof(CharacterDrop), "m_dropArea");
            if (s_genListMI == null || s_dropItemsMI == null) return;

            var list = s_genListMI.Invoke(__instance, null)
                as System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<UnityEngine.GameObject, int>>;
            if (list == null || list.Count == 0) return;

            float dropArea = s_dropAreaFI != null ? (float)(s_dropAreaFI.GetValue(__instance) ?? 0f) : 0f;
            UnityEngine.Vector3 pos = __instance.transform.position;

            s_dropItemsMI.Invoke(__instance, new object[] { list, pos, dropArea });
            int total = 0;
            foreach (var kv in list) total += kv.Value;
            Plugin.Log?.LogInfo($"[drop-fix] forced DropItems for '{__instance.name}' (vanilla skipped) — totalSpawned={total}");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[drop-fix] force-call err: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
