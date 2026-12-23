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
    PmxPlayer performance;
    SecondaryMotion secondary;
    internal PmxPlayer Performance => performance;
    internal SecondaryMotion Secondary => secondary;
    internal bool Cull;
    internal int TerrainMask;
#if CB_IL2CPP
    internal Func<SkinnedMeshRenderer, EFT.Player> PlayerOwner;
    float supportAt = -1, supportY;
    bool terrainFailed;
    void Plant(float dt, bool visible) {
        if (rig.Preview || terrainFailed) return;
        try {
            var actor = PlayerOwner?.Invoke(rig.Drivers[0]);
            bool plant = TerrainMask != 0 && visible && actor && actor.MovementContext != null;
            if (plant && actor.MovementContext.IsGrounded) {
                supportAt = Time.time;
                supportY = actor.Position.y;
            } else if (plant) {
                plant = Time.time - supportAt < .055f && Mathf.Abs(actor.Position.y - supportY) < .025f;
            } else supportAt = -1;
            animation.PlantFeet(dt, TerrainMask, plant ? actor.Transform.Original : null, plant,
                plant && actor.IsSprintEnabled);
        } catch (Exception error) {
            terrainFailed = true;
            Debug.LogWarning("CharacterBridge foot placement " + rig.P.id + ": " + error);
        }
    }
#endif
    bool sleeping;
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

    // Bind after Portrait.Track so PMX can update the per-instance paint.
    internal void Attach(Portrait portrait) {
        var p = rig.P;
        var data = p.art.role?.performance;
        if (data != null) {
            performance = new PmxPlayer(data, rig.Skin, portrait);
#if CB_CLIENT
            performance.ExtensionRig = rig;
#endif
        }
        var mesh = rig.Skin.sharedMesh;
        if (p.secondary?.Length > 0 || p.upperContact?.Valid(mesh) == true ||
            mesh.GetBlendShapeIndex(ResponseMesh.Left + "+") >= 0 ||
            mesh.GetBlendShapeIndex(ResponseMesh.Right + "+") >= 0)
            secondary = new SecondaryMotion(rig, Environment.TickCount);
    }

    internal void Restore() => performance?.Restore();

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
        if (performance != null) animation.BlinkGain = art.role.performance.Get("blink", 1);
        animation.Animate(dt, art.blink && (performance == null || animation.BlinkGain > .01f), art.ambient, 0, 0);
        bool visible = rig.Preview || !Cull || rig.Skin.isVisible;
#if CB_IL2CPP
        Plant(dt, visible);
#endif
        animation.Physics(dt, art.cloth, art.tissue, visible);
        if (secondary != null) {
            if (visible) secondary.Step(sleeping ? .15f : dt, art.hair, art.cloth, art.ornaments, art.blink, art.ambient);
            else secondary.ReducedPose(true, false);
            sleeping = !visible;
        }
        if (performance != null && visible) {
            performance.Face = animation.Face;
            performance.Mix = animation.FaceMix;
            performance.Step(dt, animation.ActionId, 0);
        }
        optics?.Apply(dt, animation);
        gaze?.Step(dt, animation.EyeMotionActive, optics?.Motion ?? 1);
    }

    public void Dispose() {
        var previous = animation;
        animation = null;
        try { secondary?.Stop(); }
        finally {
            secondary = null;
            try { performance?.Dispose(); }
            finally { performance = null; previous?.Dispose(); }
        }
    }
}
}
