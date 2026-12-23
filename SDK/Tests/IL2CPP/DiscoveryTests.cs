using System.Text.Json;
using CharacterBridge;
using SPTushonka.Custom.Models;
using SPTushonka.Custom.Utils;

static class DiscoveryTests
{
    static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    internal static void Run(string game)
    {
        if (!File.Exists(Path.Combine(game, ".cb-fixture")) || File.Exists(Path.Combine(game, "EscapeFromTarkov.exe")))
            throw new InvalidOperationException("Use an isolated registration fixture");
        Check(BepInEx.Paths.GameRootPath == game, "isolated SPT loader path");
        var items = JsonSerializer.Deserialize<BundleItem[]>(File.ReadAllBytes(Path.Combine(game, "manifest.json")), BundleItem.SerializerOptions)!;
        foreach (var item in items) BundleManager.Bundles[item.FileName] = item;
        var found = RoleDiscovery.Scan(new(), default);
        int expected = Directory.GetDirectories(Path.Combine(game, "SPT_Runtime/user/mods/CharacterBridge.Server/Roles")).Length;
        Check(found.Count == expected && found.Values.All(row => row.Ready), "verified role set");
        foreach (var (key, row) in found)
            Console.WriteLine($"PASS {key} {row.File.Length} bytes {row.File.Crc:X8}");

        var key1 = found.Keys.First();
        var match = BundleManager.Bundles[key1];
        var cache = Path.GetFullPath(Path.Combine(game, "SPT_Runtime/user/cache/bundles", match.Crc.ToString("X8"), key1));
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        using (var output = new FileStream(cache, FileMode.CreateNew, FileAccess.Write))
            output.Write("test invalid cached file"u8);
        var corrupt = RoleDiscovery.Scan(found, default);
        Check(!RoleDiscovery.StillCurrent(key1, found[key1].File), "cache change during async load");
        Check(corrupt[key1].Problem == "CRC mismatch", "corrupt download");
        File.Copy(found[key1].File.Path, cache, true);
        var fixedCache = RoleDiscovery.Scan(corrupt, default);
        Check(fixedCache[key1].Ready && fixedCache[key1].File.Path == cache, "cache repair");
        File.Delete(cache);
        Check(RoleDiscovery.Scan(fixedCache, default)[key1] == found[key1], "local file fallback");

        const string invalid = "characterbridge/missing.bundle";
        BundleManager.Bundles[invalid] = new BundleItem(invalid, 1, [], "../outside");
        Check(!RoleDiscovery.Scan(found, default)[invalid].Ready, "outside mods");
        BundleManager.Bundles[invalid] = match;
        Check(!RoleDiscovery.Scan(found, default)[invalid].Ready, "mismatched manifest key");
        BundleManager.Bundles[invalid] = new BundleItem(invalid, 1, [], "user/mods/test");
        Check(RoleDiscovery.Scan(found, default)[invalid].Problem == "file not yet available", "missing");
        BundleManager.Bundles.TryRemove(invalid, out _);

        var messages = new List<string>();
        var discovery = new RoleDiscovery(messages.Add);
        discovery.Tick();
        discovery.Suspend();
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (messages.Count < expected && timeout.Elapsed < TimeSpan.FromSeconds(20))
        {
            discovery.Tick();
            Thread.Sleep(5);
        }
        Check(messages.Count == expected && messages.All(x => x.StartsWith("Verified ")), "worker lifecycle");
        Check(discovery.HasVerified && discovery.TryVerified(key1, out var verified) && verified == found[key1].File &&
              RoleDiscovery.StillCurrent(key1, verified) &&
              !RoleDiscovery.StillCurrent(key1, verified with { Crc = verified.Crc ^ 1 }) &&
              !RoleDiscovery.StillCurrent(key1, verified with { Length = verified.Length + 1 }) &&
              !RoleDiscovery.StillCurrent(key1, verified with { WriteTicks = verified.WriteTicks - 1 }),
              "verified load source");
        BundleManager.Bundles.TryRemove(key1, out _);
        Check(!RoleDiscovery.StillCurrent(key1, found[key1].File), "manifest removal during async load");
        discovery.Suspend();
        Check(!discovery.HasVerified && !discovery.TryVerified(key1, out _), "verified snapshot survived suspend");
        Console.WriteLine("PASS SPTushonka manifest, cache recovery, isolation, cancellation and restart");
    }
}
