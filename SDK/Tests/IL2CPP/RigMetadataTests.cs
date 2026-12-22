using System.Text.Json.Nodes;
using CharacterBridge;

static class RigMetadataTests
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
    }

    private static void Reject(Action read)
    {
        try { read(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid rig accepted");
    }

    internal static void Run()
    {
        var overrides = new FitValues();
        const string fit = """{"version":2,"role":"Pilot","changes":[{"key":"clearance","value":96}]}""";
        overrides.Decode(fit, "Pilot");
        var saved = overrides.Encode("Pilot");
        overrides.Decode(saved, "Pilot");
        Check(overrides["clearance"] == 70 && overrides.Revision == 0, "equipment clamp without mesh rebuild");
        Reject(() => overrides.Decode(saved, "Other"));
        Check(overrides.Encode("Pilot") == saved, "preserve equipment settings on wrong role");
        const string raw = """
            {"id":"Pilot","root":"arm","firstPerson":"Pilot_hands","renderApi":2,"selectors":["top"],
             "joints":[{"source":"arm","driver":"u"},{"source":"elbow","driver":"m"},{"source":"palm","driver":"p"}],
             "chains":[{"start":"arm","mid":"elbow","end":"palm"}],"scale":1,
             "hands":{"version":2},"package":{"id":"foreign"}}
            """;
        const string descriptor = """
            {"id":"Pilot","version":"1.0.0","sdkVersion":"0.9.0","minimumClient":"0.9.0","vertexLayout":"BindUV4",
             "packageFormat":1,"renderApi":2,"rigApi":1,"workshopApi":1,"requiredFeatures":["Portrait"],
             "optionalFeatures":["FutureOptics"]}
            """;
        Profile Read(string json, string contract) => RigMetadata.Read("pilot", json, contract, null, 20);
        var pilot = Read(raw, descriptor);
        Check(pilot.package.id == "Pilot" && pilot.hands == null && pilot.package.unavailable.SequenceEqual(["FutureOptics"]),
            "case-preserving ID, optional features and nonserialized caches");
        Check(Read(raw, null).package.packageFormat == 0, "legacy envelope");
        foreach (var bad in new[] { "", "null", "{}", descriptor + "{}", descriptor.Replace("Pilot", "Other"),
                     descriptor.Replace("Portrait", "FutureRenderer"), descriptor.Replace("0.9.0", "9.0.0"),
                     descriptor.Replace("BindUV4", "RestColor32F"), descriptor.Replace("\"rigApi\":1", "\"rigApi\":1,\"rigApi\":1") })
            Reject(() => Read(raw, bad));
        foreach (var bad in new[] { "null", raw + "{}", raw.Replace("Pilot", "Other"), raw.Replace("\"scale\":1", "\"scale\":1e300"),
                     raw.Replace("\"end\":\"palm\"", "\"end\":\"toe\""), raw.Replace("\"source\":\"elbow\"", "\"source\":\"arm\""),
                     raw.Replace("\"top\"", "\"top\",\"top\""), raw.Replace("\"renderApi\":2", "\"renderApi\":3"),
                     raw.Replace("\"chains\":[", "\"chains\":[null,"), raw.Replace("\"joints\":[", "\"joints\":[null,"),
                     raw.Replace("\"mid\":\"elbow\"", "\"mid\":\"arm\""), raw.Replace("\"driver\":\"p\"", "\"driver\":\"u\""),
                     raw.Replace("\"scale\":1", "\"palms\":[{\"wrist\":\"palm\"}],\"scale\":1") })
            Reject(() => Read(bad, descriptor));
        Console.WriteLine("PASS rig validation, compatibility and malformed metadata rejection");
    }

    internal static void Source(string file)
    {
        var profile = System.Text.Json.JsonSerializer.Deserialize<Profile>(File.ReadAllText(file),
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true, AllowDuplicateProperties = false });
        profile.Validate();
    }

    internal static void Export(string workspace)
    {
        string id = Path.GetFileNameWithoutExtension(Directory.GetFiles(Path.Combine(workspace, "Profiles"), "*.json").Single());
        string output = Path.Combine(workspace, "Unity", "Assets", "Output", id);
        string Load(string name) => File.ReadAllText(Path.Combine(output, name + ".json"));
        string marker = $"RIG METADATA PASS {id} vertices=";
        string row = File.ReadLines(Path.Combine(workspace, "grip.log")).Single(line => line.StartsWith(marker, StringComparison.Ordinal));
        int count = int.Parse(row.AsSpan(marker.Length));
        string role = Load("CharacterProfile"), contract = Load("CharacterBridge"), hands = Load("HandProfile");
        Profile Read(string cache, int vertices) => RigMetadata.Read(id.ToLowerInvariant(), role, contract, cache, vertices);
        var p = Read(hands, count);
        Check(p.outfit != null && p.art != null && p.secondary != null && p.joints.Length == 52, "full pilot rig metadata");
        p.art.Validate();
        var settings = File.ReadAllText(Path.Combine(workspace, "Unity", RoleSettings.PathFor(id)));
        var roleSettings = RigMetadata.ReadSettings<RoleSettings>(settings);
        Check(roleSettings != null && roleSettings.version > 0 && roleSettings.performance == null, "role metadata");
        if (p.package.requiredFeatures.Contains("PMX"))
        {
            var performance = PmxPerformance.Parse(Load("Performance"));
            Check(performance.vertices == count, "PMX display vertex count");
        }
        Check(p.id == id && p.package.packageFormat == 1 && p.hands != null && p.hands.Valid(p, count), "pilot measurements");
        Check(Read(hands, count + 1).hands == null && Read("{", count).hands == null, "stale or corrupt measurement cache");
        var corrupt = JsonNode.Parse(hands);
        corrupt.AsObject().Remove("version");
        Check(Read(corrupt.ToJsonString(), count).hands == null, "missing hand version");
        corrupt["version"] = 2;
        corrupt["sides"][0]["lengths"][0] = 0;
        Check(Read(corrupt.ToJsonString(), count).hands == null, "degenerate finger");
        Console.WriteLine($"PASS {p.id} vertices={count} joints={p.joints.Length} chains={p.chains.Length} palms={p.palms.Length}");
    }
}
