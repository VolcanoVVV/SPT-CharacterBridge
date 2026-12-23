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

    static int Draw(Rig rig, Shader shader, PortraitStyle style) {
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

    internal static void Run(Profile p, GameObject prefab, string[] paths, Mesh[] parts, Shader shader) {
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
                    Require(loads == 2 && resources.Active && resources.Contour, "Duplicate or missing Core shader load");
                    var shared = resources.Renderer(new RigAddresses(Array.Empty<string>()));
                    Require(shared && RigAssets.Load<Shader>(shared, RigAddresses.Portrait).name == "CharacterBridge/Portrait" &&
                            shared == resources.Renderer(new RigAddresses(Array.Empty<string>())) &&
                            !resources.Renderer(new RigAddresses(new[] {RigAddresses.Portrait})) && loads == 3, "Renderer selection");
                    var style = new PortraitStyle();
                    style.Apply(resources.Contour, 1);
                    pixels = Draw(rig, shader, style);
                    resources.Release();
                    Require(!resources.Active && !resources.Contour && !shared && Portrait.lighting == null, "Core resource leak");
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
