using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using CharacterBridge;

internal static class OverviewMotionTests {
#if CB_MANAGED_CLOTH
    const bool Managed = true;
#else
    const bool Managed = false;
#endif
    static void Check(bool valid, string message) {
        if (!valid) throw new InvalidDataException(message);
    }

    static void Distance(Profile p, AssetBundle bundle, RigAssets assets, List<SkinnedMeshRenderer> parts) {
        using var rig = new Rig(p, assets.Prefab, new Matcher(p).Groups(parts).Single());
        rig.SetPreview(true);
        rig.Show();
        using var motion = new OverviewMotion(rig, bundle, assets, 77) { DistanceLod = true };
        const float dt = 1f / 120;
        Check(motion.AdvanceDetail(100, dt) == dt && rig.Detail == CharacterDetail.Level.Full, "preview detail");
        Check(CharacterDetail.PresentationDelta(true, .8f) == .05f &&
            CharacterDetail.PresentationDelta(false, .8f) == .8f, "streaming delta");
        rig.SetPreview(false);
        foreach (int rate in new[] { 30, 60, 120 }) {
            float step = 1f / rate, elapsed = 0;
            int updates = 0;
            motion.AdvanceDetail(0, step);
            for (int frame = 0; frame < rate; ++frame) {
                float sample = motion.AdvanceDetail(frame == 0 ? 12 : 11, step);
                if (sample > 0) { updates++; elapsed += sample; }
                rig.UpdatePose();
                motion.Tick(step);
            }
            Check(updates == 30 && Mathf.Abs(elapsed - 1) < .00001f && rig.Detail == CharacterDetail.Level.Medium,
                "medium detail cadence or hysteresis");
            Check(motion.AdvanceDetail(28, step) == 0 && motion.Far, "far transition");
            rig.UpdatePose();
            motion.Tick(step);
            Check(motion.AdvanceDetail(25, step) == 0 && motion.Far, "far hysteresis");
            motion.AdvanceDetail(23, step);
            Check(!motion.Far && rig.Detail == CharacterDetail.Level.Medium, "far wake");
            rig.UpdatePose();
            motion.Tick(step);
            Check(motion.AdvanceDetail(9, step) == step && rig.Detail == CharacterDetail.Level.Full, "full recovery");
        }
        var camera = new GameObject("LOD test").AddComponent<Camera>();
        try {
            camera.enabled = false;
            camera.fieldOfView = 60;
            float normal = CharacterDetail.Distance(camera, Vector3.forward * 30);
            camera.fieldOfView = 15;
            float zoom = CharacterDetail.Distance(camera, Vector3.forward * 30);
            Check(normal > 28 && zoom < 10, "zoom protection");
        } finally { UnityEngine.Object.DestroyImmediate(camera.gameObject); }
        motion.DistanceLod = false;
        Check(motion.AdvanceDetail(100, dt) == dt && !motion.Far, "distance option off");
        Debug.Log("DETAIL PASS " + p.id + " medium=30 far=sleep wake zoom preview override");
    }

    internal static void Run(Profile p, AssetBundle bundle, RigAssets assets, List<SkinnedMeshRenderer> parts) {
        Distance(p, bundle, assets, parts);
#if CB_DANCE_TEST
        PlaybackTests.Run(p, bundle, assets, parts);
#endif
        var reference = ClipData.Load(bundle);
        foreach (var hz in new[] {30, 60, 120}) {
            using var rig = new Rig(p, assets.Prefab, new Matcher(p).Groups(parts).Single());
            rig.SetPreview(true);
            rig.Show();
            var origin = rig.Anchor.position;
            var bones = rig.Skin.bones.ToDictionary(b => b.name);
            var cloth = (p.outfit.skirtRoots ?? Array.Empty<string>()).SelectMany(n =>
                bones[n].GetComponentsInChildren<Transform>(true).Skip(1)).Distinct().ToArray();
            var rest = cloth.Select(t => t.localPosition).ToArray();
            var idle = string.IsNullOrEmpty(p.outfit.ambient?.clip) ? Array.Empty<Transform>() :
                reference[p.outfit.ambient.clip].bone.Select(n => bones[n]).ToArray();
            var rotations = idle.Select(t => t.localRotation).ToArray();
            var lids = p.blinkKeys.Select(k => rig.Skin.sharedMesh.GetBlendShapeIndex(k)).Where(i => i >= 0).ToArray();
            float dt = 1f / hz, blink = 0, turn = 0, displacement = 0;
            int count = 16 * hz;
            var trace = new Vector3[checked(count * cloth.Length)];
            using var animation = new OverviewMotion(rig, bundle, assets, 23);
            Check(animation.ClothReady == (p.outfit.skirtRoots?.Length > 2), "Missing or unexpected cloth");
            try {
                // Warm up on a stationary host, then move every sample. The same source
                // is compiled once against the editor component and once against the player solver.
                for (int frame = 0; frame < 32; ++frame) { rig.UpdatePose(); animation.Tick(dt); }
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int frame = 0; frame < count; ++frame) {
                    float t = frame * dt;
                    rig.Anchor.position = origin + new Vector3(.04f * Mathf.Sin(t * 6), .024f * Mathf.Sin(t * 9), 0);
                    rig.UpdatePose();
                    animation.Tick(dt);
                    foreach (int index in lids) blink = Mathf.Max(blink, rig.Skin.GetBlendShapeWeight(index));
                    for (int i = 0; i < idle.Length; ++i)
                        turn = Mathf.Max(turn, Quaternion.Angle(rotations[i], idle[i].localRotation));
                    for (int i = 0; i < cloth.Length; ++i) {
                        var position = cloth[i].localPosition;
                        trace[frame * cloth.Length + i] = position * rig.VisualScale;
                        float diff = Vector3.Distance(rest[i], position);
                        Check(diff >= 0 && diff < float.PositiveInfinity, "Nonfinite cloth pose");
                        displacement = Mathf.Max(displacement, diff * rig.VisualScale);
                    }
                }
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Check(bytes == 0, "Overview motion allocated " + bytes);
                Check(!p.art.blink || lids.Length == 0 || blink > 1, "Blink did not play");
                Check(!p.art.ambient || idle.Length == 0 || turn > .1f, "Idle did not play");
                Check(!animation.ClothReady || displacement > 1e-6f, "No cloth movement");
                rig.Anchor.position = origin;
                rig.UpdatePose();
                animation.Tick(.25f);
                for (int i = 0; i < cloth.Length; ++i)
                    Check(Vector3.Distance(rest[i], cloth[i].localPosition) * rig.VisualScale < .0001f, "Cloth reset drift");
                animation.Dispose();
                animation.Tick(dt);
                foreach (int index in lids)
                    Check(Mathf.Abs(rig.Skin.GetBlendShapeWeight(index)) < .01f, "Lid not restored");
                using var writer = new BinaryWriter(File.Open("../cloth-" + p.id + "-" + hz + ".bin",
                    FileMode.CreateNew, FileAccess.Write));
                foreach (var point in trace) {
                    writer.Write(point.x);
                    writer.Write(point.y);
                    writer.Write(point.z);
                }
                Debug.Log(FormattableString.Invariant($"OVERVIEW MOTION PASS {p.id} managed={Managed} hz={hz} bytes={bytes} blink={blink:F3} idle={turn:F3} clothMM={displacement * 1000:F4}"));
            } finally { rig.Anchor.position = origin; }
        }
    }
}
