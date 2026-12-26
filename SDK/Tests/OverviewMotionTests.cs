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

    // The preview-only test below does not call Attach. Exercise the actual
    // solver independently, including contacts, a teleport and a quality change.
    static byte[] Springs(Profile p, AssetBundle bundle, RigAssets assets, List<SkinnedMeshRenderer> parts, int hz, byte[] reference=null) {
        if (p.secondary == null || p.secondary.Length == 0) return null;
        using var rig = new Rig(p, assets.Prefab, new Matcher(p).Groups(parts).Single());
        rig.SetPreview(true);
        rig.Show();
        var origin = rig.Anchor.position;
        var bones = rig.Skin.bones.ToDictionary(t => t.name);
        var chain = p.secondary.Select(n => bones[n.bone]).Distinct().ToArray();
        using var animation = new OverviewMotion(rig, bundle, assets, 23);
        var solver = new SecondaryMotion(rig, 18657) { ReducePasses=reference!=null };
        try {
            int frames = hz * 4;
            float dt = 1f / hz;
            using var bytes = new MemoryStream(checked(frames * chain.Length * 28));
            using var writer = new BinaryWriter(bytes);
            int resets = 0;
            var times = new double[frames];
            long alloc = 0;
            var sample = new MotionProfile();
            var study = reference==null ? new MotionStudy(p,bones) : null;
            double setup=0, chains=0, fit=0, panels=0, contacts=0, arms=0, write=0;
            long candidates=0, pushes=0, passes=0;
            if (hz == 60 && reference==null) {
                var byBone = p.secondary.ToDictionary(n=>bones[n.bone]);
                foreach (var group in p.secondary.GroupBy(n=>n.group)) {
                    var nodes = group.Select(n=>bones[n.bone]).ToArray();
                    Debug.Log($"MOTION RIG {p.id} {group.Key} nodes={nodes.Length} roots={nodes.Count(b=>!b.parent||!byBone.TryGetValue(b.parent,out var parent)||parent.group!=group.Key)} parents={nodes.Select(b=>b.parent).Distinct().Count()}");
                }
            }
            for (int i = -32; i < frames; ++i) {
                float t = Mathf.Max(i, 0) * dt;
                rig.Anchor.position = origin + new Vector3(.04f * Mathf.Sin(t * 6), .024f * Mathf.Sin(t * 9), i >= hz * 2 ? 1 : 0);
                rig.UpdatePose();
                animation.Tick(dt);
                solver.CollisionQuality = i >= hz * 3 ? MotionContacts.Quality.Legacy : MotionContacts.Quality.High;
                long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                solver.Step(dt, 1, 1, 1, true, true, sample);
                long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                if (i >= 0) {
                    times[i] = elapsed * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    alloc += GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
                }
                if(i>=0)study?.Read(dt,i==0||solver.LastReset);
                if (solver.Contacts!=null)
                    Check(sample.Passes==(solver.CollisionQuality==MotionContacts.Quality.Legacy?0:reference==null?3:2), "bad collision budget");
                if (i < 0) continue;
                if (solver.LastReset) resets++;
                setup+=sample.Setup; chains+=sample.Chains; fit+=sample.Fit; panels+=sample.Panels;
                contacts+=sample.Contacts; arms+=sample.Arms; write+=sample.Write;
                candidates+=sample.Candidates; pushes+=sample.Pushes; passes+=sample.Passes;
                Check(sample.Nodes==solver.Count && sample.Write<=sample.Panels+sample.Contacts, "Invalid profiling counters");
                Check(sample.Before<=sample.Setup && sample.Fit==sample.After+sample.Upper+sample.Hem &&
                      sample.FitCycles==0, "Invalid motion substage totals or player probe in editor");
                foreach (var bone in chain) {
                    var q = bone.rotation;
                    var a = bone.position;
                    Check(a.sqrMagnitude < float.PositiveInfinity && Mathf.Abs(Quaternion.Dot(q,q)-1) < .001f, "Invalid spring pose");
                    writer.Write(q.x); writer.Write(q.y); writer.Write(q.z); writer.Write(q.w);
                    writer.Write(a.x); writer.Write(a.y); writer.Write(a.z);
                }
            }
            Check(solver.LastSeconds == dt && resets > 0 && bytes.Length == (long)frames * chain.Length * 28, "Missing spring step or reset");
            Check(alloc==0, "Managed allocation in warmed solver");
            if (reference!=null) {
                // Compare against the same recorded timeline, including the
                // jump and the return to Legacy. Read world-space positions.
                var data=bytes.GetBuffer();
                Check(reference.Length==bytes.Length, "motion comparison length");
                double sum=0;float peak=0;
                for (int k=16;k<bytes.Length;k+=28) {
                    float D(int offset)=>BitConverter.ToSingle(data,k+offset)-BitConverter.ToSingle(reference,k+offset);
                    var distance=new Vector3(D(0),D(4),D(8)).magnitude*1000;
                    peak=Mathf.Max(peak,distance);sum+=distance*distance;
                }
                Check(sum>=0 && sum<double.PositiveInfinity,"Non-finite adaptive position");
                Array.Sort(times);
                Debug.Log(FormattableString.Invariant($"MOTION ADAPT {p.id} hz={hz} rmsMM={Math.Sqrt(sum/(frames*chain.Length)):F5} maxMM={peak:F5} passes={passes} median={times[frames/2]:F5} p95={times[frames*95/100]:F5}"));
                return null;
            }
            Debug.Log(FormattableString.Invariant($"MOTION PARTS {p.id} hz={hz} setup={setup/frames:F5} chains={chains/frames:F5} fit={fit/frames:F5} panels={panels/frames:F5} contacts={contacts/frames:F5} arms={arms/frames:F5} write={write/frames:F5} candidates={candidates} pushes={pushes}"));
            study.Report(p.id,hz);
            Array.Sort(times);
            Debug.Log(FormattableString.Invariant($"MOTION COST {p.id} hz={hz} median={times[frames/2]:F5} p95={times[frames*95/100]:F5} p99={times[frames*99/100]:F5} alloc={alloc}"));
            bytes.Position = 0;
            using var sha = System.Security.Cryptography.SHA256.Create();
            var digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            Debug.Log($"SPRING TRACE {p.id} hz={hz} nodes={chain.Length} active={solver.Count} frames={frames} resets={resets} sha={digest}");
            return bytes.ToArray();
        } finally {
            rig.Anchor.position = origin;
            solver.Stop();
        }
    }

    internal static void Run(Profile p, AssetBundle bundle, RigAssets assets, List<SkinnedMeshRenderer> parts) {
        Distance(p, bundle, assets, parts);
#if CB_DANCE_TEST
        PlaybackTests.Run(p, bundle, assets, parts);
#endif
        var reference = ClipData.Load(bundle);
        foreach (var hz in new[] {30, 60, 120}) {
            var motionReference=Springs(p, bundle, assets, parts, hz);
            if (motionReference!=null) Springs(p,bundle,assets,parts,hz,motionReference);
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
