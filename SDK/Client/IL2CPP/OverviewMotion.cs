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
    internal bool Cull, DistanceLod, AdaptiveContacts;
    ContactBudget contactBudget;
    internal MotionContacts.Quality Quality = MotionContacts.Quality.High;
    readonly CharacterDetail detail = new CharacterDetail();
    float springDelta;
    internal bool Far => rig.Detail == CharacterDetail.Level.Far;

    // Render passes compute their own projected distance. Simulation uses a single
    // stable camera per frame and never inherits the last icon or optic camera.
    internal void PrepareDetail(float dt) {
        float distance = 0;
#if CB_IL2CPP
        if (DistanceLod && !rig.Preview && PlayerOwner?.Invoke(rig.Drivers[0]) is { } actor &&
            actor && !actor.IsYourPlayer && rig.Anchor)
            distance = CharacterDetail.Distance(EFT.CameraControl.CameraManager.Instance?.Camera, rig.Anchor.position);
#endif
        AdvanceDetail(distance, dt);
    }

    internal float AdvanceDetail(float distance, float dt) {
        springDelta = detail.Advance(DistanceLod && !rig.Preview ? distance : 0, dt);
        rig.Detail = detail.Tier;
        if (secondary != null)
            secondary.CollisionQuality = detail.Tier == CharacterDetail.Level.Medium && Quality > MotionContacts.Quality.Medium
                ? MotionContacts.Quality.Medium : Quality;
        return springDelta;
    }
    internal int TerrainMask;
#if CB_IL2CPP
    internal WorkshopRuntime.RolePose Layer;
    int extensionAction;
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

    internal static Dictionary<string, ClipData> ReadClips(Profile p, AssetBundle bundle, RigAssets assets, bool actions) {
        var clips = new Dictionary<string, ClipData>(StringComparer.Ordinal);
        var path = "assets/output/" + p.id.ToLowerInvariant() + "/tracks.bytes";
        if (assets.Addresses.Has(path))
            ClipData.Decode(RigAssets.Load<TextAsset>(bundle, path).bytes, clips, actions);
        return clips;
    }

    internal OverviewMotion(Rig rig, AssetBundle bundle, RigAssets assets, int seed, Dictionary<string, ClipData> shared = null) {
        this.rig = rig;
        var p = rig.P;
        var clips = shared ?? ReadClips(p, bundle, assets, false);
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
        animation.EyeMotionStrength = Far ? 0 : EyeMotion;
        if (!Far) optics?.Prepare(dt, animation);
        if (performance != null) animation.BlinkGain = art.role.performance.Get("blink", 1);
        int action = 0;
        float elapsed = 0, yaw = 0;
        float? heading = null;
        bool follow = false;
#if CB_IL2CPP
        if (Layer?.host.stage is { } stage && (stage.Sampling || animation.ActionId != 0)) {
            if (Layer.actor) yaw = Layer.actor.Rotation.x;
            var pose = stage.Sample(Layer, yaw);
            action = pose.id;
            elapsed = pose.elapsed;
            heading = pose.heading;
            follow = stage.Gaze(rig.Preview);
        }
        if (action != 0 || extensionAction != 0)
            API.Foundation.Advance(rig.ExtensionActor, ref extensionAction, elapsed >= 0 ? action : 0, Mathf.Max(0, elapsed));
#endif
        Animate(dt, art.blink && (performance == null || animation.BlinkGain > .01f), art.ambient, action, elapsed, heading, yaw, follow, optics, gaze);
    }

    internal void Animate(float dt, bool blink, bool ambient, int action, float elapsed, float? heading, float yaw,
                          bool follow, OverviewOptics optics = null, OverviewGaze gaze = null) {
        var art = rig.P.art;
#if CB_IL2CPP
        var trace = !rig.Preview ? Diagnostics.FrameTrace.Current : null;
        long start = trace != null ? Diagnostics.FrameTrace.Start() : 0;
#endif
        animation.Animate(dt, blink && !Far, ambient && !Far, action, elapsed, heading, yaw);
        bool visible = rig.Preview || !Cull || rig.Skin.isVisible;
#if CB_IL2CPP
        Plant(dt, visible && !Far);
        if (trace != null) {
            trace.Work.Action |= action != 0 || animation.ActionId != 0;
            trace.Work.Animation += Diagnostics.FrameTrace.Since(start);
            start = Diagnostics.FrameTrace.Start();
        }
#endif
        animation.Physics(dt, art.cloth, art.tissue, visible && !Far);
#if CB_IL2CPP
        if (trace != null) {
            trace.Work.Cloth += Diagnostics.FrameTrace.Since(start);
            start = Diagnostics.FrameTrace.Start();
        }
#endif
        if (secondary != null) {
            bool sleep = !visible || Far;
            float step = rig.Detail == CharacterDetail.Level.Full ? dt : springDelta;
            secondary.ReducePasses = contactBudget.Update(dt, AdaptiveContacts && !sleep &&
                !rig.Preview && rig.Detail == CharacterDetail.Level.Full && Quality == MotionContacts.Quality.High);
            if (sleep || !sleeping && step <= 0) secondary.ReducedPose(sleep, visible && dt > 0);
#if CB_IL2CPP
            else if (trace != null && (sleeping || step > 0)) {
                secondary.Step(sleeping ? .15f : step, art.hair, art.cloth, art.ornaments, art.blink, art.ambient, trace.Motion);
                trace.AddMotion();
            }
#endif
            else secondary.Step(sleeping ? .15f : step, art.hair, art.cloth, art.ornaments, art.blink, art.ambient);
            sleeping = sleep;
#if CB_IL2CPP
            if (trace != null) trace.Work.Secondary += Diagnostics.FrameTrace.Since(start);
#endif
        }
        if (Far) return;
        if (performance != null && visible) {
#if CB_IL2CPP
            if (trace != null) start = Diagnostics.FrameTrace.Start();
#endif
            performance.Face = animation.Face;
            performance.Mix = animation.FaceMix;
            performance.Step(dt, animation.ActionId, Mathf.Max(0, elapsed));
#if CB_IL2CPP
            if (trace != null) trace.Work.Pmx += Diagnostics.FrameTrace.Since(start);
#endif
        }
#if CB_IL2CPP
        if (trace != null) start = Diagnostics.FrameTrace.Start();
#endif
        optics?.Apply(dt, animation);
#if CB_IL2CPP
        if (trace != null) {
            trace.Work.Optics += Diagnostics.FrameTrace.Since(start);
            start = Diagnostics.FrameTrace.Start();
        }
#endif
        gaze?.Step(dt, animation.EyeMotionActive, optics?.Motion ?? 1, animation.ActionId != 0, follow);
#if CB_IL2CPP
        if (trace != null) trace.Work.Gaze += Diagnostics.FrameTrace.Since(start);
#endif
    }

    public void Dispose() {
#if CB_IL2CPP
        Layer?.host.targets.Remove(Layer);
        Layer = null;
        if (extensionAction != 0) API.Foundation.Advance(rig.ExtensionActor, ref extensionAction, 0, 0);
#endif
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
