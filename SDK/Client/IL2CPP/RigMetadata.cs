using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace CharacterBridge;

// Read just the rig from CharacterProfile. Renderer, outfit and role extensions
// have their own validation and must not be activated by this reader.
internal static class RigMetadata
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    private static readonly JsonSerializerOptions Settings = new(Options) { MaxDepth = 12 };

    internal static T ReadSettings<T>(string json) => JsonSerializer.Deserialize<T>(json, Settings);

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            for (var i = info.Properties.Count - 1; i >= 0; i--)
                if (info.Properties[i].AttributeProvider?.IsDefined(typeof(NonSerializedAttribute), false) == true)
                    info.Properties.RemoveAt(i);
        });
        return new JsonSerializerOptions
        {
            IncludeFields = true,
            AllowDuplicateProperties = false,
            MaxDepth = 32,
            TypeInfoResolver = resolver
        };
    }

    // Only call on the Unity thread, after the bundle has been verified and loaded.
    internal static (Profile Profile, UnityEngine.SkinnedMeshRenderer Avatar) FromBundle(UnityEngine.AssetBundle bundle, string key)
    {
        if (key == null || !RoleDiscovery.RoleKey(key)) throw new InvalidDataException("Invalid role bundle key");
        var stem = key["characterbridge/".Length..^".bundle".Length];
        var assets = new RigAssets(bundle, stem);
        return (Read(stem, assets.ProfileJson, assets.Descriptor, assets.Hands, assets.Vertices), assets.Avatar);
    }

    internal static Profile Read(string id, string profile, string descriptor, string hands, int vertices)
    {
        if (string.IsNullOrEmpty(id) || profile is not { Length: > 0 and <= 1048576 } || vertices <= 0)
            throw new InvalidDataException("CB110 missing or invalid rig inputs");
        try
        {
            var p = JsonSerializer.Deserialize<Profile>(profile, Options);
            if (p == null || !string.Equals(id, p.id, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("CB102 profile ID mismatch");
            p.Validate();
            // Only the absence of a descriptor selects the legacy envelope.
            p.package = PackageContract.ForProfile(p.id, p.renderApi, descriptor);
            if (string.IsNullOrWhiteSpace(p.firstPerson))
                throw new InvalidDataException("CB110 missing first-person selector");
            // Optional author measurements are a cache, never an extra source of geometry.
            // Resolve() remeasures from bind poses if they are absent, invalid or stale.
            if (hands is { Length: > 0 and < 8192 })
            {
                try
                {
                    var cached = JsonSerializer.Deserialize<HandProfile>(hands, Options);
                    if (cached?.Valid(p, vertices) == true) p.hands = cached;
                }
                catch (JsonException) { }
            }
            return p;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("CB110 malformed rig metadata", ex);
        }
    }
}
