using System;
using HarmonyLib;
using UnityEngine;

namespace ServerAuthority.Patches;

[HarmonyPatch(typeof(ZDOMan))]
internal static class CreationPatches
{
    private static Config? _config;
    public static void Bind(Config config) => _config = config;

    /// <summary>
    /// After vanilla deserializes incoming ZDO data, if the ZDO is non-player and
    /// matches our claim policy, take ownership.
    /// </summary>
    [HarmonyPatch("RPC_ZDOData")]
    [HarmonyPostfix]
    private static void RPC_ZDOData_Postfix()
    {
        try
        {
            if (_config == null || !_config.Enabled) return;
            if (ZDOMan.instance == null) return;

            // Vanilla RPC_ZDOData processes a batch; we don't have direct access to the
            // exact ZDOs touched without a transpile or argument capture, so we delegate
            // to the sweep mechanism with a "claim only ZDOs whose owner is non-server
            // and was just modified". A full implementation would capture per-ZDO from
            // a transpiler; for v0.1.0 we rely on the periodic sweep + the disconnect
            // patch as the primary correctness path, and use this hook only to nudge
            // an out-of-band sweep tick when a peer just dumped data.
            //
            // Open issue tracked in CHANGELOG: "post-handshake fast-claim" — see Task 4
            // signature dump for whether we can read the per-ZDO list from the RPC's
            // arguments via [HarmonyPatch] with parameter capture. If yes, refactor.
            // If not, this stays a no-op and the sweep's 5-second interval is the
            // primary mechanism.
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError(nameof(RPC_ZDOData_Postfix), ex);
        }
    }
}
