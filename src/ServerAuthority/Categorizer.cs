using System;
using System.Collections.Generic;

namespace ServerAuthority;

public static class Categorizer
{
    private static readonly Dictionary<string, ZdoCategory> _exact = new(StringComparer.Ordinal)
    {
        ["Player"] = ZdoCategory.Player,
    };

    public static ZdoCategory Classify(string? prefabName)
    {
        if (string.IsNullOrEmpty(prefabName)) return ZdoCategory.Other;

        // Strip "(Clone)" suffix that Unity Instantiate appends.
        var name = prefabName.EndsWith("(Clone)", StringComparison.Ordinal)
            ? prefabName[..^"(Clone)".Length]
            : prefabName;

        return _exact.TryGetValue(name, out var cat) ? cat : ZdoCategory.Other;
    }
}
