using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CharacterBridge {
// One animation clock per clone. Only load the display's own idle tracks;
// action libraries and external clips have independent lifetimes.
internal sealed class OverviewMotion : IDisposable {
    readonly Rig rig;
    Presentation animation;
    internal Presentation Presentation => animation;
    internal bool ClothReady => animation?.ClothReady ?? false;
    internal float EyeMotion = 1, AmbientRotation = 1;

    internal OverviewMotion(Rig rig, AssetBundle bundle, RigAssets assets, int seed) {
        this.rig = rig;
        var p = rig.P;
        var clips = new Dictionary<string, ClipData>(StringComparer.Ordinal);
        var path = "assets/output/" + p.id.ToLowerInvariant() + "/tracks.bytes";
        if (assets.Addresses.Has(path))
            ClipData.Decode(RigAssets.Load<TextAsset>(bundle, path).bytes, clips, false);
        Validate(p.outfit.blink, clips);
        Validate(p.outfit.ambient, clips);
        animation = new Presentation(rig, clips, seed, false);
    }

    internal static void Validate(ClipRule rule, Dictionary<string, ClipData> clips) {
        if (string.IsNullOrEmpty(rule?.clip)) return;
        if (!clips.ContainsKey(rule.clip) || !(rule.minDelay >= 0 && rule.maxDelay >= rule.minDelay &&
            rule.maxDelay < float.PositiveInfinity))
            throw new InvalidDataException("Invalid overview track or delay " + rule.clip);
    }

    internal void Tick(float dt, OverviewOptics optics = null, OverviewGaze gaze = null) {
        if (animation == null || !(dt > 0 && dt < float.PositiveInfinity)) return;
        var art = rig.P.art;
        animation.BlinkRate = 1;
        animation.AmbientRotation = AmbientRotation;
        animation.EyeMotionStrength = EyeMotion;
        optics?.Prepare(dt, animation);
        animation.Animate(dt, art.blink, art.ambient, 0, 0);
        animation.Physics(dt, art.cloth, art.tissue, true);
        optics?.Apply(dt, animation);
        gaze?.Step(dt, animation.EyeMotionActive, optics?.Motion ?? 1);
    }

    public void Dispose() {
        var previous = animation;
        animation = null;
        previous?.Dispose();
    }
}
}
