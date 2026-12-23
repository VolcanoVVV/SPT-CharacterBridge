using System.Text.Json.Nodes;
using CharacterBridge;
using UnityEngine;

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
        var tracks = new Dictionary<string, ClipData> { ["idle"] = new ClipData() };
        void Travel(float norm, float distance)
        {
            using var stream = new MemoryStream();
            using var data = new BinaryWriter(stream);
            data.Write(0x31424354u); data.Write((byte)1);
            data.Write("test"); data.Write(.5f); data.Write(2);
            data.Write((byte)1); data.Write((byte)0); data.Write("root");
            for (int i = 0; i < 2; ++i)
            {
                data.Write(0f); data.Write(0f); data.Write(0f); data.Write(norm);
            }
            for (int i = 0; i < 2; ++i)
            {
                data.Write(distance); data.Write(0f); data.Write(0f);
            }
            var result = new Dictionary<string, ClipData>();
            ClipData.Decode(stream.ToArray(), result, true);
            Check(result["test"].rotations[0][1].w == norm && result["test"].travel[1].x == distance,
                "rotation and travel fields");
        }
        Travel(-1, .5f);
        Reject(() => Travel(0, 0));
        Reject(() => Travel(float.NaN, 0));
        Reject(() => Travel(1, .501f));
        Reject(() => Travel(1, float.NaN));
        OverviewMotion.Validate(null, tracks);
        OverviewMotion.Validate(new ClipRule { clip = "idle" }, tracks);
        Reject(() => OverviewMotion.Validate(new ClipRule { clip = "missing" }, tracks));
        Reject(() => OverviewMotion.Validate(new ClipRule { clip = "idle", minDelay = 12, maxDelay = 1 }, tracks));
        Reject(() => OverviewMotion.Validate(new ClipRule { clip = "idle", maxDelay = float.NaN }, tracks));
        foreach (float badWeight in new[] { float.NegativeInfinity, float.PositiveInfinity, float.NaN })
        {
            using var stream = new MemoryStream();
            using var data = new BinaryWriter(stream);
            data.Write(0x31424354u);
            data.Write((byte)1);
            data.Write("bad"); data.Write(.25f); data.Write(2);
            data.Write((byte)0); data.Write((byte)1);
            data.Write("blink"); data.Write(0f); data.Write(badWeight);
            Reject(() => ClipData.Decode(stream.ToArray(), tracks, false));
            Check(tracks.Count == 1, "invalid facial clip exposed");
        }
        const string settings = "assets/settings.json";
        var plain = new RigAddresses([settings, RigAddresses.Portrait, "other/cbperformance.json", "assets/cbperformance.json.meta"]);
        var pmx = new RigAddresses([settings, RigAddresses.Portrait, "Assets/CBPerformance.json"]);
        var manifest = PackageContract.Create("Pilot", ["Portrait", "EmbeddedRenderer", "RoleSettings"]);
        plain.CheckRequired(manifest, settings);
        Check(!plain.Has(RigAddresses.Performance) && pmx.Has(RigAddresses.Performance), "optional PMX exact address");
        manifest.requiredFeatures = ["PMX"];
        pmx.CheckRequired(manifest, settings);
        Reject(() => plain.CheckRequired(manifest, settings));
        Reject(() => new RigAddresses(["assets/a", "Assets/A"]));
        Reject(() => new RigAddresses(null));
        foreach (string feature in new[] { "EmbeddedRenderer", "RoleSettings" })
            Reject(() => new RigAddresses([]).CheckRequired(PackageContract.Create("Pilot", [feature]), settings));
        Check(CharacterAsset.IsKey(CharacterAsset.Key("Test01")) && !CharacterAsset.IsKey(null) &&
              !CharacterAsset.IsKey("characterbridge/../file.bundle") &&
              !CharacterAsset.IsKey("characterbridge/MixedCase.bundle"), "display key policy");
        var uv = new Vector4[78285];
        var colors = new Color[uv.Length];
        uv[^1] = new Vector4 { x = -1, y = 2, z = .75f, w = 8 };
        colors[^1] = new Color { r = -1, g = 2, b = .75f, a = 8 };
        CharacterAsset.VerifyRest(uv, colors);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 32; i++) CharacterAsset.VerifyRest(uv, colors);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "bind stream allocated");
        Reject(() => CharacterAsset.VerifyRest([], []));
        Reject(() => CharacterAsset.VerifyRest(uv.AsSpan(1), colors));
        colors[^1].a = 9;
        Reject(() => CharacterAsset.VerifyRest(uv, colors));
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.MaxValue })
        {
            colors[^1].a = uv[^1].w = value;
            Reject(() => CharacterAsset.VerifyRest(uv, colors));
        }
        Console.WriteLine("PASS rest stream validation, 32 x 78285 managed vertices 0 B");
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

    // Exercise the actual bindings and the objects consumed by OverviewMotion.
    // Material channels are exercised separately on live Unity Portrait instances.
    static void MotionSliders(Profile p)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".cfg");
        var cfg = new BepInEx.Configuration.ConfigFile(path, false) { SaveOnConfigSet = false };
        var authored = p.art.role;
        var role = new RoleSettings {
            label = authored.label, performance = authored.performance,
            controls = (authored.controls ?? []).Where(c => c.target is "eyeMotion" or "ambientRotation").ToArray()
        };
        var bindings = new WorkshopRuntime.RoleBindings(cfg, p.id, role);
        void CheckRange(string section, string key, float min, float max, Func<float> read)
        {
            if (!cfg.TryGetEntry<float>(section + "." + p.id, key, out var entry))
                throw new InvalidDataException("Missing motion control " + key);
            foreach (float expected in new[] { min, max, (float)entry.DefaultValue })
            {
                entry.Value = expected;
                bindings.Sync(null, null, true);
                Check(read() == expected, "Motion control did not reach driver " + key);
            }
        }
        foreach (var c in role.controls)
            CheckRange("Role", c.id, c.min, c.max, () => c.target == "eyeMotion" ? bindings.EyeMotion : bindings.AmbientRotation);
        foreach (var c in role.performance?.sliders ?? [])
            CheckRange("Performance", c.id, c.min, c.max, () => role.performance.Get(c.id, float.NaN));
        Check(!File.Exists(path), "Motion control test touched disk");
        Console.WriteLine($"PASS workshop {p.id} motion={role.controls.Length} performance={role.performance?.sliders.Length ?? 0} min/max/reset");
    }

    static void Workshop(Profile p)
    {
        MotionSliders(p);
        Tuning(p.id);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".cfg");
        var cfg = new BepInEx.Configuration.ConfigFile(path, false) { SaveOnConfigSet = false };
        // Validate live config entries without constructing a native EyeSettings or Mesh.
        var settings = new WorkshopRuntime.RoleBindings(cfg, p.id, p.art.role);
        int count = cfg.Count;
        settings.Expose(p);
        try
        {
            int expected = 1 + (p.art.role.controls?.Length ?? 0) + (p.art.role.performance?.sliders?.Length ?? 0);
            Check(count >= expected && cfg.Keys.Any(k => k.Section == "Body." + p.id), "missing role page");
            foreach (var control in p.art.role.controls ?? Array.Empty<RoleControl>())
            {
                Check(CharacterBridge.API.Workshop.TryRead(p.id, control.id, out var value), "unbound role setting");
                Check(!CharacterBridge.API.Workshop.TryWrite(p.id, control.id, float.NaN) &&
                    !CharacterBridge.API.Workshop.TryWrite(p.id, control.id, float.MaxValue), "invalid value accepted");
                Check(CharacterBridge.API.Workshop.TryWrite(p.id, control.id, control.min) &&
                    CharacterBridge.API.Workshop.TryRead(p.id, control.id, out var min) && min == control.min &&
                    CharacterBridge.API.Workshop.TryWrite(p.id, control.id, value), "workshop API round trip");
            }
            _ = new WorkshopRuntime.RoleBindings(cfg, p.id, p.art.role);
            Check(cfg.Count == count && !File.Exists(path), "rebind wrote or duplicated settings");
            Console.WriteLine($"PASS workshop {p.id} controls={count} rebind and API");
        }
        finally { CharacterBridge.API.Workshop.Clear(); }
    }

    static void Tuning(string role)
    {
        var folder = Directory.CreateTempSubdirectory("CB-Workshop-").FullName;
        var file = new BepInEx.Configuration.ConfigFile(Path.Combine(folder, "test.cfg"), false)
            { SaveOnConfigSet = false };
        int changes = 0;
        using var tuning = new WorkshopRuntime.Tuning(file, role, role, _ => changes++);
        Check(file.Count == FitValues.Schema.Length + HandValues.Schema.Length, "partial tuning schema");
        var arms = file.Bind("Equipment." + role, "arms", 1f);
        var depth = file.Bind("Hands." + role, "depth", 0f);
        arms.Value = .5f;
        depth.Value = 5f;
        Check(changes == 2 && tuning.Save(true), "override writes");
        tuning.Dispose();
        arms.Value = 1;
        depth.Value = 0;
        Check(changes == 2 && tuning.equipment["arms"] == .5f && tuning.hands["depth"] == 5,
            "disposed settings still subscribed");
        using var copy = new WorkshopRuntime.Tuning(file, role, role, _ => changes++);
        Check(changes == 2 && arms.Value == .5f && depth.Value == 5 && copy.Save(false),
            "hand or equipment override import");
        Console.WriteLine($"PASS workshop {role} tuning={file.Count} JSON persistence and release");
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
        var tracks = new Dictionary<string, ClipData>(StringComparer.Ordinal);
        ClipData.Decode(File.ReadAllBytes(Path.Combine(output, "Tracks.bytes")), tracks, false);
        OverviewMotion.Validate(p.outfit.blink, tracks);
        OverviewMotion.Validate(p.outfit.ambient, tracks);
        Console.WriteLine($"PASS {id} overview clips={tracks.Count} skirtRoots={p.outfit.skirtRoots?.Length ?? 0}");
        Check(p.outfit != null && p.art != null && p.secondary != null && p.joints.Length == 52, "full pilot rig metadata");
        p.art.Validate();
        // BuildBridge aliases the last generated descriptor to RoleSettings.PathFor.
        // Test the asset that was actually bundled, not an earlier authoring recipe
        // or an intermediate VeilSettings file left in the same directory.
        var manifest = Path.Combine(workspace, "Build", "SDK", id.ToLowerInvariant() + ".bundle.manifest");
        var files = File.ReadLines(manifest).Where(line => line.StartsWith("- Assets/", StringComparison.Ordinal))
            .Select(line => line[2..]).ToHashSet(StringComparer.Ordinal);
        var descriptor = files.Single(path => path.EndsWith("Settings.json", StringComparison.Ordinal));
        Check(descriptor == RoleSettings.PathFor(id) ||
              (descriptor.StartsWith($"Assets/Output/{id}/", StringComparison.Ordinal) &&
               Path.GetFileName(descriptor) == descriptor[$"Assets/Output/{id}/".Length..] &&
               !descriptor.Contains('\\') && !descriptor.Contains(':')), "unexpected role settings path");
        var roleSettings = RoleSettings.Parse(File.ReadAllText(Path.Combine(workspace, "Unity", descriptor)));
        Check(roleSettings != null && roleSettings.version > 0 && roleSettings.performance == null, "role metadata");
        p.art.role = roleSettings;
        if (files.Contains($"Assets/Output/{id}/Performance.json"))
            roleSettings.performance = PmxPerformance.Parse(Load("Performance"));
        Console.WriteLine($"Workshop descriptor {descriptor} materials={roleSettings.controls?.Length ?? 0}");
        Workshop(p);
        string equipment = Load("EquipmentProfile");
        var measurement = CharacterAsset.ReadEquipment(equipment, id, count);
        Check(measurement != null && measurement.pelvis.y > 0 && measurement.shoulder.y > measurement.pelvis.y,
            "equipment measurement vectors");
        Check(CharacterAsset.ReadEquipment(equipment, id, count + 1) == null &&
              CharacterAsset.ReadEquipment(equipment, "Wrong", count) == null, "stale equipment");
        foreach (string field in new[] { "version", "front", "width", "eye", "shoulder", "pelvis" })
        {
            var incomplete = JsonNode.Parse(equipment).AsObject();
            incomplete.Remove(field);
            Check(CharacterAsset.ReadEquipment(incomplete.ToJsonString(), id, count) == null, "missing " + field);
        }
        foreach (var bad in new[] { "{", "null", new string(' ', 16385), equipment.Insert(1, "\"version\":2,") })
            Check(CharacterAsset.ReadEquipment(bad, id, count) == null, "invalid equipment cache");
        Console.WriteLine($"PASS {id} settings, equipment cache and recovery");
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
