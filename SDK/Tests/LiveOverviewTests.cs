using System;
using System.IO;
using System.Linq;
using UnityEngine;
using CharacterBridge;
using CharacterBridge.Tests;
using Object = UnityEngine.Object;

internal static class LiveOverviewTests {
    static void Require(bool condition, string message) {
        if (!condition) throw new InvalidDataException(message);
    }

    static void CheckGaze(Rig rig, OverviewPortrait portrait, Camera camera) {
        var bones = rig.Skin.bones;
        var initial = bones.Select(b => b.localRotation).ToArray();
        var config = new GazeSettings { threshold = 0, limit = 18 };
        using var gaze = new OverviewGaze(rig, config, Debug.LogError);
        var position = camera.transform.position;
        var rotation = camera.transform.rotation;
        void Restored() {
            Require(!gaze.Held, "Gaze remained pinned");
            for (int i = 0; i < bones.Length; i++)
                Require(bones[i].localRotation == initial[i], "Gaze drift " + bones[i].name);
        }
        try {
            Require(gaze.Ready, "Missing head");
            portrait.Observed = gaze.Observed;
            camera.transform.position = rig.RootTarget + new Vector3(3, 0, 4);
            camera.transform.LookAt(rig.RootTarget);
            gaze.Step(1f / 60, false, 1);
            Require(!gaze.Held, "Gaze without an observed camera");
            camera.Render();
            portrait.Tick();
            Require(gaze.Held && gaze.Turn > .1f && gaze.Turn < 18.1f, "Invalid gaze turn " + gaze.Turn);
            float turn = gaze.Turn;
            camera.Render();
            Require(gaze.Turn == turn, "Repeated gaze in another camera pass");
            gaze.Restore();
            Restored();
            gaze.Step(1f / 60, true, 1);
            Require(gaze.Held, "Lost lens before skinning");
            gaze.Restore();
            config.enabled = false;
            gaze.Step(1f / 60, false, 1);
            camera.Render();
            Restored();
            config.enabled = true;
            gaze.Step(1f / 60, false, 1);
            Require(!gaze.Held, "Reused stale target");
            var alternate = new GameObject("Secondary preview").AddComponent<Camera>();
            try {
                alternate.CopyFrom(camera);
                alternate.enabled = false;
                alternate.transform.position = position;
                alternate.transform.rotation = rotation;
                alternate.Render();
                Require(gaze.Held, "Failed to reacquire gaze on a different camera");
            } finally {
                portrait.Effect.Detach(alternate);
                alternate.targetTexture = null;
                Object.DestroyImmediate(alternate.gameObject);
            }
            gaze.Dispose();
            Restored();
            Debug.Log($"PORTRAIT GAZE PASS {rig.P.id} turn={turn:F2}");
        } finally {
            portrait.Observed = null;
            camera.transform.position = position;
            camera.transform.rotation = rotation;
        }
    }

    static int Draw(Rig rig, Shader shader, PortraitStyle style, AssetBundle pack, RigAssets assets) {
        const int width = 512, height = 768;
        var mesh = rig.Skin.sharedMesh;
        var measured = Portrait.MeasureSlots(mesh);
        Require(measured.Length == mesh.subMeshCount && measured.Any(b => b.size.sqrMagnitude > 0), "Missing submesh bounds");
        for (int slot = 0; slot < measured.Length; ++slot) {
            if (mesh.GetIndexCount(slot) == 0) continue;
            var expected = mesh.GetSubMesh(slot).bounds;
            Require((measured[slot].min - expected.min).magnitude < .001f &&
                    (measured[slot].max - expected.max).magnitude < .001f, "Submesh bounds mismatch " + slot);
        }
        var camera = new GameObject("Preview readback").AddComponent<Camera>();
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        var old = RenderTexture.active;
        var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try {
            camera.enabled = false;
            camera.renderingPath = RenderingPath.Forward;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.09f, .12f, .15f);
            camera.orthographic = true;
            camera.orthographicSize = 1.2f;
            camera.cullingMask = 1 << rig.Skin.gameObject.layer;
            camera.targetTexture = target;
            var descriptor = target.descriptor;
            const Camera.MonoOrStereoscopicEye mono = Camera.MonoOrStereoscopicEye.Mono;
            // Native 5.0 Camera_inventory reports stereoEnabled even for this
            // single-slice UI target. No need to turn XR on in the editor.
            var inventory = new RenderTexture(1248, 1814, 24);
            try {
                Require(PortraitInput.AcceptEye(true, true, inventory, mono), "Rejected 5.0 inventory");
                Require(PortraitInput.AcceptEye(true, false, inventory, mono, true) &&
                        PortraitInput.AcceptEye(true, false, null, mono, true), "Rejected mono RenderStack camera");
                Require(!PortraitInput.AcceptEye(true, false, null, mono, true, true) &&
                        !PortraitInput.AcceptEye(false, false, inventory, mono, true, true) &&
                        !PortraitInput.AcceptEye(true, false, inventory, Camera.MonoOrStereoscopicEye.Right, true) &&
                        !PortraitInput.AcceptEye(false, false, null, Camera.MonoOrStereoscopicEye.Left, true),
                        "Accepted an XR camera or an eye pass");
                Debug.Log($"PLAYER MONO PASS {rig.P.id} game target/backbuffer, XR and per-eye exclusion");
                Require(!PortraitInput.AcceptEye(true, false, inventory, mono) &&
                        !PortraitInput.AcceptEye(true, true, null, mono) &&
                        !PortraitInput.AcceptEye(true, true, inventory, Camera.MonoOrStereoscopicEye.Left),
                        "Leaked inventory exception into ordinary or stereo rendering");
            } finally { Object.DestroyImmediate(inventory); }
            Require(PortraitInput.MonoPreview(descriptor, mono), "Rejected mono UI texture");
            Require(!PortraitInput.MonoPreview(descriptor, Camera.MonoOrStereoscopicEye.Left) &&
                    !PortraitInput.MonoPreview(descriptor, Camera.MonoOrStereoscopicEye.Right), "Accepted active stereo eye");
            descriptor.vrUsage = VRTextureUsage.TwoEyes;
            Require(!PortraitInput.MonoPreview(descriptor, mono), "Accepted packed stereo");
            descriptor.vrUsage = VRTextureUsage.None;
            descriptor.dimension = UnityEngine.Rendering.TextureDimension.Tex2DArray;
            descriptor.volumeDepth = 2;
            Require(!PortraitInput.MonoPreview(descriptor, mono), "Accepted layered target");
            camera.transform.position = rig.RootTarget + Vector3.forward * 4;
            camera.transform.rotation = Quaternion.LookRotation(Vector3.back);
            Color32[] Read(string label = null) {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                image.Apply(false);
                if (label != null) File.WriteAllBytes("../" + rig.P.id + "-" + label + ".png", image.EncodeToPNG());
                return image.GetPixels32();
            }
            rig.Skin.forceRenderingOff = true;
            var blank = Read();
            Require(blank.All(c => c.Equals(blank[0])), "Other geometry in overview readback");
            rig.Skin.forceRenderingOff = false;
            int original = camera.commandBufferCount;
            var position = camera.transform.position;
            var first = Read();
            var toon = Read("Toon");
            Require(first.SequenceEqual(toon), "Unstable comparison image");
            int pixels = toon.Count(c => !c.Equals(blank[0]));
            Require(pixels > 512 && pixels < width * height * 3 / 4, "Unexpected preview coverage " + pixels);
            using (var portrait = new OverviewPortrait(rig, shader, 0, Debug.Log)) {
                style.Apply(portrait.Effect);
                var painted = Read("Portrait");
                portrait.Tick();
                Require(portrait.Completed == 1 && portrait.Prepared == 1, "Missing camera callbacks " + portrait.Status);
                int attached = camera.commandBufferCount;
                Require(attached >= original + 2, "Missing capture or composite buffer");
                int changed = 0, error = 0, brighter = 0;
                for (int i = 0; i < painted.Length; ++i) {
                    var a = toon[i];
                    var b = painted[i];
                    if (b.r > 245 && b.b > 245 && b.g < 8) error++;
                    if (a.Equals(blank[0])) continue;
                    if (Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>12) changed++;
                    if (b.r + 2*b.g + b.b > a.r + 2*a.g + a.b + 32) brighter++;
                }
                Require(changed > pixels / 4 && brighter > pixels / 10 && error < 50,
                    $"Missing Portrait shading or shader error changed={changed} brighter={brighter} errors={error}");
                camera.Render();
                portrait.Tick();
                Require(camera.commandBufferCount == attached && portrait.Completed == 2, "Duplicate or missing buffer");
                camera.transform.position += Vector3.right * 8;
                var outside = Read();
                portrait.Tick();
                Require(camera.commandBufferCount == original && outside.SequenceEqual(blank), "Stale offscreen composite");
                camera.transform.position = position;
                camera.Render();
                portrait.Tick();
                Require(portrait.Completed == 3 && camera.commandBufferCount == attached, "Failed to reacquire camera");
                CheckGaze(rig, portrait, camera);
                var originals = rig.Skin.sharedMaterials;
                var settings = new EyeSettings { iris = .2f, white = .3f, opacity = .8f };
                using (var motion = new OverviewMotion(rig, pack, assets, 23))
                using (var optics = new OverviewOptics(rig, portrait.Effect, settings, Debug.LogError)) {
                    Require(optics.Active, "Eye driver unavailable");
                    Require(rig.P.optics.shadow >= 0 || rig.P.optics.lids?.Ready != true || optics.Lids, "Lid receiver unavailable");
                    const float dt = 1f / 60;
                    for (int i = 0; i < 120; ++i) {
                        optics.Restore();
                        rig.UpdatePose();
                        motion.Tick(dt, optics);
                    }
                    long baseline = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 120; ++i) {
                        optics.Restore();
                        rig.UpdatePose();
                        motion.Tick(dt, optics);
                    }
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - baseline;
                    Require(bytes == 0, "Overview optics allocated " + bytes);
                    var eyes = Read("Eyes");
                    settings.enabled = false;
                    optics.Restore();
                    // Keep the identical pose and camera for a material-only comparison.
                    var off = Read();
                    int diff = eyes.Zip(off, (a,b) => Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)).Count(d => d > 9);
                    Require(optics.Active && (!optics.Lids || diff > 0), "No visible eye effect");
                    motion.Tick(dt, optics);
                    Require(optics.Active, "Failed to release film");
                    settings.enabled = true;
                    var signal = new EyeSignals { preview = true, aiming = true, sprinting = true, damage = 36, exhausted = true };
                    var response = optics.Response;
                    optics.Prepare(dt, motion.Presentation, signal);
                    Require(response.aim == 0 && response.run == 0 && response.hurt == 0 && response.fatigue == 0,
                        "Preview sampled combat signals");
                    signal.preview = false;
                    settings.focus = settings.breath = settings.tired = settings.flinch = 0;
                    optics.Prepare(dt, motion.Presentation, signal);
                    Require(response.aim == 0 && response.run == 0 && response.hurt == 0 && response.fatigue == 0,
                        "Disabled combat reaction");
                    settings.focus = settings.breath = settings.tired = settings.flinch = 1;
                    signal.damage = 0;
                    for (int k = 0; k < 120; k++) optics.Prepare(dt, motion.Presentation, signal);
                    signal.damage = 36;
                    optics.Prepare(dt, motion.Presentation, signal);
                    optics.Apply(dt, motion.Presentation);
                    Require(optics.Active && response.aim > .99f && response.run > .9f && response.hurt > .9f &&
                        response.fatigue > .8f && response.Motion < .2f && response.Speed > 1.4f && response.blink > .7f,
                        "Missing actor eye reaction");
                    for (int k = 0; k < 600; ++k) optics.Prepare(dt, motion.Presentation, EyeSignals.Rest);
                    Require(response.aim < .001f && response.run < .001f && response.hurt < .001f && response.fatigue < .001f,
                        "Actor eye response leaked after returning to rest");
                    Debug.Log($"EYE SIGNALS PASS {rig.P.id} preview/disabled/active/rest");
                    Debug.Log($"PORTRAIT EYES PASS {rig.P.id} lids={optics.Lids} pixels={diff} bytes={bytes}");
                }
                Require(rig.Skin.sharedMaterials.SequenceEqual(originals), "Eye material leak");
                rig.UpdatePose();
                Debug.Log($"PORTRAIT OVERVIEW {rig.P.id} changed={changed}/{pixels} brighter={brighter} buffers={attached-original}");
            }
            Require(camera.commandBufferCount == original, "Leaked command buffers " + camera.commandBufferCount);
            var restored = Read("Restored");
            int residual = toon.Zip(restored, (a,b) => !a.Equals(b)).Count(d => d);
            Require(residual == 0, "Original camera pixels changed " + residual);
            // A UI camera can retain a layout rect while rendering to a texture.
            // Read the actual target to check projection, coverage and cleanup.
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.renderingPath = RenderingPath.DeferredShading;
            camera.orthographic = false;
            camera.fieldOfView = 34;
            var layout = new Rect(.17f, .08f, .52f, .79f);
            camera.rect = layout;
            Require(camera.actualRenderingPath == RenderingPath.DeferredShading, "Missing deferred rendering");
            Require(!new PortraitInput(camera,0,0,false).valid, "Changed ordinary camera policy");
            var bounds = camera.pixelRect;
            Require(bounds.width < width && bounds.height < height, "Missing partial viewport");
            var layoutToon = Read("LayoutToon");
            Debug.Log($"PORTRAIT layout {rig.P.id} path={camera.actualRenderingPath} rect={camera.rect} pixel={camera.pixelWidth}x{camera.pixelHeight} target={target.width}x{target.height}");
            using (var portrait = new OverviewPortrait(rig, shader, 0, Debug.Log)) {
                style.Apply(portrait.Effect);
                var result = Read("LayoutPortrait");
                portrait.Tick();
                Require(portrait.Completed == 1 && portrait.Prepared == 1, "Layout camera rejected " + portrait.Status);
                Require(camera.rect == layout && camera.targetTexture == target, "Changed host camera");
                int shaded = 0, outline = 0, outside = 0;
                for (int i = 0; i < result.Length; ++i) {
                    var a = layoutToon[i];
                    var b = result[i];
                    int x = i % width, y = i / width;
                    if (x < Mathf.FloorToInt(bounds.xMin) || x >= Mathf.CeilToInt(bounds.xMax) ||
                        y < Mathf.FloorToInt(bounds.yMin) || y >= Mathf.CeilToInt(bounds.yMax)) {
                        if (!a.Equals(b)) outside++;
                        continue;
                    }
                    if (Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)<=12) continue;
                    if (a.Equals(layoutToon[0])) outline++;
                    else shaded++;
                }
                Require(shaded > 1000 && outline < shaded / 10 && outside == 0,
                    $"Misaligned layout shaded={shaded} outline={outline} outside={outside}");
                int attached = camera.commandBufferCount;
                camera.rect = new Rect(.31f, .15f, .52f, .79f);
                var moved = Read();
                portrait.Tick();
                Require(!moved.SequenceEqual(result), "Ignored viewport movement");
                camera.rect = layout;
                Require(Read().SequenceEqual(result), "Stale pixels after viewport movement");
                portrait.Tick();
                Require(camera.commandBufferCount == attached && portrait.Completed == 3, "Viewport buffer accumulation");
                camera.targetTexture = null;
                Require(!new PortraitInput(camera,0,0,false,true).valid, "Accepted partial backbuffer");
                camera.rect = new Rect(.25f,.25f,.5f,.5f);
                Require(!new PortraitInput(camera,0,0,true,false,true).valid, "Accepted offset screen output");
                foreach (float scale in new[] { .5f, 2f/3, .75f }) {
                    camera.rect = new Rect(0,0,scale,scale);
                    var frame = new PortraitInput(camera,0,0,true,false,true);
                    Require(frame.valid && frame.viewport == frame.Full && !frame.local &&
                            frame.width == camera.scaledPixelWidth && frame.height == camera.scaledPixelHeight &&
                            frame.width < Screen.width && frame.height < Screen.height &&
                            !new PortraitInput(camera,0,0,true,false).valid &&
                            !new PortraitInput(camera,0,0,true,true).valid, "Invalid scene input " + scale + " / " + frame.rejection);
                }
                camera.rect = layout;
                Debug.Log("PLAYER VIEWPORT PASS " + rig.P.id);
                camera.targetTexture = target;
                Debug.Log($"PORTRAIT layout pixels {rig.P.id} shaded={shaded} outline={outline} outside={outside}");
            }
            Require(camera.commandBufferCount == original && Read().SequenceEqual(layoutToon), "Layout camera not restored");
            Debug.Log($"PORTRAIT OVERVIEW PASS {rig.P.id} residual={residual}");
            return pixels;
        } finally {
            rig.Skin.forceRenderingOff = false;
            camera.targetTexture = null;
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(camera.gameObject);
        }
    }

    internal static void Run(Profile p, GameObject prefab, string[] paths, Mesh[] parts, Shader shader, AssetBundle pack, RigAssets assets) {
        var actor = new GameObject("Live actor fixture");
        try {
            var bones = ProbeSkeleton.Create(actor, paths, parts[0]);
            var host = actor.AddComponent<SkinnedMeshRenderer>();
            host.sharedMesh = parts[0];
            host.bones = bones;
            host.rootBone = bones[0];
            actor.layer = 28;
            var hat = new GameObject("Hat").AddComponent<MeshRenderer>();
            hat.transform.SetParent(actor.transform, false);
            var hidden = new GameObject("Already hidden").AddComponent<MeshRenderer>();
            hidden.transform.SetParent(actor.transform, false);
            hidden.forceRenderingOff = true;
            var disabled = new GameObject("Disabled").AddComponent<MeshRenderer>();
            disabled.transform.SetParent(actor.transform, false);
            disabled.enabled = false;
            void Restored() {
                Require(!host.forceRenderingOff && !hat.forceRenderingOff && hidden.forceRenderingOff &&
                        !disabled.forceRenderingOff && !disabled.enabled, "Original renderer flags lost");
                Require(host.sharedMesh == parts[0] && bones.SequenceEqual(host.bones), "Host mesh or bones changed");
            }
            int pixels;
            using (var trial = new LiveOverview(actor, p, prefab, paths, parts)) {
                Require(trial.Hidden == 2 && trial.Matched == paths.Length && host.forceRenderingOff &&
                        hat.forceRenderingOff && !disabled.forceRenderingOff, "Temporary host visibility");
                var rig = trial.Current;
                Require(rig.Anchor == bones[0] && rig.Skin.gameObject.layer == actor.layer, "Wrong anchor or layer");
                trial.Tick();
                int loads = 0;
                using (var resources = new PortraitResources(part => {
                    loads++;
                    return AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-" + part.ToLowerInvariant() + ".bundle"));
                })) {
                    resources.Activate();
                    resources.Activate();
                    resources.LoadEyes(Debug.LogError);
                    resources.LoadEyes(Debug.LogError);
                    Require(loads == 3 && resources.Active && resources.Contour && EyeDriver.Filter, "Duplicate or missing Core shader load");
                    var shared = resources.Renderer(new RigAddresses(Array.Empty<string>()));
                    Require(shared && RigAssets.Load<Shader>(shared, RigAddresses.Portrait).name == "CharacterBridge/Portrait" &&
                            shared == resources.Renderer(new RigAddresses(Array.Empty<string>())) &&
                            !resources.Renderer(new RigAddresses(new[] {RigAddresses.Portrait})) && loads == 4, "Renderer selection");
                    var style = new PortraitStyle();
                    style.Apply(resources.Contour, 1);
                    pixels = Draw(rig, shader, style, pack, assets);
                    resources.Release();
                    Require(!resources.Active && !resources.Contour && !shared && Portrait.lighting == null &&
                            ReferenceEquals(EyeDriver.Filter, null), "Core resource leak");
                    Debug.Log("PORTRAIT CORE PASS " + p.id);
                }
                Vector3 initial = rig.Model.transform.position;
                Vector3 before = bones[0].position;
                Quaternion rotation = bones[0].rotation;
                for (int i = 1; i <= 30; ++i) {
                    var shift = Vector3.right * (i * .002f);
                    bones[0].position = before + shift;
                    trial.Tick();
                    Require(Vector3.Distance(rig.Model.transform.position, initial + shift) < .0001f,
                        "Preview did not follow the actor");
                    Require(bones[0].position == before + shift && bones[0].rotation == rotation, "Wrote to actor");
                }
                Require(trial.Frames == 31 && trial.MaxDrift < .0001f, "Unstable preview pivot");
                trial.Dispose();
                Require(!rig.Model, "Leaked overview clone");
            }
            Restored();
            try {
                using var trial = new LiveOverview(actor, p, prefab, paths, parts);
                actor.SetActive(false);
                trial.Tick();
                throw new Exception("Inactive actor kept ticking");
            } catch (InvalidOperationException error) when (error.Message == "Overview closed") { }
            Restored();
            actor.SetActive(true);
            var duplicate = new GameObject(p.joints.Last(j => j.source != p.root).driver);
            duplicate.transform.SetParent(bones[0], false);
            try {
                using var rejected = new LiveOverview(actor, p, prefab, paths, parts);
                throw new Exception("Accepted duplicate live joint");
            } catch (InvalidDataException error) when (error.Message.StartsWith("Missing or ambiguous")) { }
            Restored();
            Debug.Log("LIVE OVERVIEW PASS " + p.id + " pixels=" + pixels + " frames=31 restored");
        } finally { Object.DestroyImmediate(actor); }
    }
}
