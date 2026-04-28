using BepInEx.Logging;

namespace ShepherdMod;

internal static class Diagnostics
{
    private static ManualLogSource? _log;

    public static void Initialize(ManualLogSource log) => _log = log;

    public static void Banner(string version)
        => _log?.LogInfo($"ShepherdMod v{version} loaded — headless shepherd peer for Avledet+ServerAuthority");

    public static void Info(string message)        => _log?.LogInfo(message);
    public static void Warn(string message)        => _log?.LogWarning(message);
    public static void NoOp(string reason)         => _log?.LogInfo($"no-op: {reason}");

    public static void LogPatchError(string patch, System.Exception ex)
        => _log?.LogError($"patch '{patch}' threw: {ex.GetType().Name}: {ex.Message}");
}
