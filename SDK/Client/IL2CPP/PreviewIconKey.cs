using System;

namespace CharacterBridge;

// EFT persists face cards across game and plugin upgrades. Keep its equipment
// and customization identity, but version the rendered result for our heads.
internal static class PreviewIconKey
{
    internal static string Role(string path)
    {
        const string prefix = "volcano_", suffix = "/head.bundle";
        if (path == null || !path.StartsWith(prefix, StringComparison.Ordinal) ||
            !path.EndsWith(suffix, StringComparison.Ordinal)) return null;
        int length = path.Length - prefix.Length - suffix.Length;
        if (length is < 2 or > 30) return null;
        string key = "characterbridge/" + path.Substring(prefix.Length, length) + ".bundle";
        return RoleDiscovery.RoleKey(key) ? key : null;
    }

    internal static int Version(int original, uint crc)
    {
        const uint portraitRevision = 0x43425002;
        uint salt = crc ^ portraitRevision;
        return original ^ unchecked((int)(salt == 0 ? portraitRevision : salt));
    }
}
