using System;
using BepInEx.Unity.IL2CPP;
using EFT;

namespace CharacterBridge;

// Native POV policy stays in PlayerRoster. This optional adapter never loads
// an external assembly, patches a camera, or writes to either POV field.
internal sealed class ExternalViewAdapters
{
    const string FreecamId = "com.terkoiz.freecam";
    bool started, freecam;

    internal void Start(Action<string> log)
    {
        if (started) return;
        started = true;
        try
        {
            var chain = IL2CPPChainloader.Instance;
            if (chain == null || !chain.Plugins.TryGetValue(FreecamId, out var plugin) || plugin.Instance == null) return;
            var meta = plugin.Metadata;
            Bind(meta.GUID, meta.Version.ToString());
            log($"Terkoiz.Freecam {meta.Version} equipment compatibility={freecam}");
        }
        catch (Exception error) { freecam = false; log("External view compatibility unavailable: " + error.Message); }
    }

    internal void Bind(string id, string version) => freecam = id == FreecamId && version == "1.4.9";

    // 1.4.9 switches Player to ThirdPerson and PlayerBody to FreeCamera.
    // Accept the latter only for this adapter. Native ThirdPerson needs no plugin.
    internal bool Supports(EPointOfView view) => freecam && view == EPointOfView.FreeCamera;
    internal void Reset() => started = freecam = false;
}
