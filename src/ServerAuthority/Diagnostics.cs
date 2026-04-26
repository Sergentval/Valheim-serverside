using System;
using BepInEx.Logging;

namespace ServerAuthority;

internal static class Diagnostics
{
    private static ManualLogSource? _log;
    private static bool _debug;

    // Counters (reset every 5-min summary)
    private static int _claimsSweep;
    private static int _claimsCreate;
    private static int _claimsDisconnect;
    private static int _errors;
    private static int _backlog;

    private static DateTime _lastSummary = DateTime.UtcNow;

    public static void Initialize(ManualLogSource log)
    {
        _log = log;
    }

    public static void SetDebug(bool debug) => _debug = debug;

    public static void Banner(string version)
    {
        _log?.LogInfo($"ServerAuthority v{version} loaded.");
    }

    public static void NoOp(string reason)
    {
        _log?.LogInfo($"ServerAuthority: {reason}");
    }

    public static void ConfigDump(IConfigToggles toggles, float sweepInterval, int sweepMax)
    {
        _log?.LogInfo($"[Config] enabled={toggles.Enabled} sweep={sweepInterval}s max={sweepMax}");
        _log?.LogInfo(
            $"[Config] mobs={toggles.ClaimMobs} items={toggles.ClaimItems} structures={toggles.ClaimStructures} "
            + $"vehicles={toggles.ClaimVehicles} tameables={toggles.ClaimTameables} "
            + $"projectiles={toggles.ClaimProjectiles} terrain={toggles.ClaimTerrain} other={toggles.ClaimOther}");
    }

    public static void Warn(string msg) => _log?.LogWarning(msg);
    public static void Info(string msg) => _log?.LogInfo(msg);
    public static void Error(string msg) => _log?.LogError(msg);

    public static void Trace(string msg)
    {
        if (_debug) _log?.LogInfo($"[trace] {msg}");
    }

    public static void LogPatchError(string patchName, Exception ex)
    {
        _errors++;
        _log?.LogWarning($"[patch:{patchName}] {ex.GetType().Name}: {ex.Message}");
        if (_debug) _log?.LogWarning(ex.StackTrace);
    }

    public static void RecordClaim(ClaimSource source)
    {
        switch (source)
        {
            case ClaimSource.Sweep: _claimsSweep++; break;
            case ClaimSource.Create: _claimsCreate++; break;
            case ClaimSource.Disconnect: _claimsDisconnect++; break;
        }
    }

    public static void RecordBacklog(int n) => _backlog = n;

    public static void MaybeEmitSummary()
    {
        if (!_debug) return;
        var now = DateTime.UtcNow;
        if ((now - _lastSummary).TotalMinutes < 5) return;
        _log?.LogInfo(
            $"[ServerAuthority] last 5min: claims={_claimsSweep + _claimsCreate + _claimsDisconnect} "
            + $"(sweep={_claimsSweep} create={_claimsCreate} disconnect={_claimsDisconnect}) "
            + $"errors={_errors} backlog={_backlog}");
        _claimsSweep = _claimsCreate = _claimsDisconnect = _errors = 0;
        _lastSummary = now;
    }
}

internal enum ClaimSource { Sweep, Create, Disconnect }
