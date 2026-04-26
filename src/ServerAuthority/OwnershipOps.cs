using System.Reflection;

namespace ServerAuthority;

internal static class OwnershipOps
{
    private static readonly FieldInfo? _sessionIDField =
        typeof(ZDOMan).GetField("m_sessionID",
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic);

    private static long GetServerUid(ZDOMan man)
        => (long)(_sessionIDField?.GetValue(man) ?? 0L);

    /// <summary>
    /// Claim the ZDO for the dedicated server. No-op if already server-owned.
    /// Caller is responsible for category gating; this is the universal write point.
    /// </summary>
    public static bool ClaimForServer(ZDO zdo, ClaimSource source)
    {
        if (zdo == null) return false;
        if (ZDOMan.instance == null) return false;

        var serverUid = GetServerUid(ZDOMan.instance);
        if (zdo.GetOwner() == serverUid) return false;     // idempotent

        zdo.SetOwner(serverUid);
        zdo.DataRevision++;                                // mark dirty for broadcast
        Diagnostics.RecordClaim(source);
        Diagnostics.Trace($"claimed zdo prefab={zdo.GetPrefab():x8} prev_owner={zdo.GetOwner()} src={source}");
        return true;
    }
}
