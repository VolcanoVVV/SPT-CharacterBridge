using System;
using System.IO;

namespace CharacterBridge;

// Scoped to one view and actor. A partially assembled skeleton may become usable
// later. Do not keep reading a large bundle every half-second while it is incomplete.
internal sealed class OverviewDemand
{
    private string key;
    private RoleDiscovery.FileStamp file;
    private int failures;
    private long retryAt;

    internal bool Allow(string candidate, RoleDiscovery.FileStamp stamp, long now)
    {
        if (key != candidate || file != stamp)
        {
            Clear();
            key = candidate;
            file = stamp;
        }
        return now >= retryAt;
    }

    internal void Incomplete(long now)
    {
        retryAt = now + (1000L << failures);
        failures = Math.Min(failures + 1, 3);
    }

    internal void Reject() => retryAt = long.MaxValue;

    internal void Clear()
    {
        key = null;
        file = default;
        failures = 0;
        retryAt = 0;
    }

    // A verified filename alone must not authorize unrelated host meshes.
    internal static void Validate(string id, Profile profile)
    {
        if (profile.id != id || profile.selectors is not { Length: 3 } slots ||
            Array.IndexOf(slots, id + "_head") < 0 || Array.IndexOf(slots, id + "_top") < 0 ||
            Array.IndexOf(slots, id + "_bottom") < 0)
            throw new InvalidDataException("Overview outfit mismatch for " + id);
    }
}
