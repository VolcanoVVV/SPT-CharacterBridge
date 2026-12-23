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

    static int Draw(Rig rig) {
        const int size = 256;
        var camera = new GameObject("Preview readback").AddComponent<Camera>();
        var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
        var old = RenderTexture.active;
        var image = new Texture2D(size, size, TextureFormat.RGBA32, false);
        try {
            camera.enabled = false;
            camera.renderingPath = RenderingPath.Forward;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.green;
            camera.orthographic = true;
            camera.orthographicSize = 1.2f;
            camera.cullingMask = 1 << rig.Skin.gameObject.layer;
            camera.targetTexture = target;
            camera.transform.position = rig.RootTarget + Vector3.forward * 4;
            camera.transform.rotation = Quaternion.LookRotation(Vector3.back);
            int Read() {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                return image.GetPixels32().Count(c => c.g < 245 || c.r > 10 || c.b > 10);
            }
            rig.Skin.forceRenderingOff = true;
            Require(Read() == 0, "Other geometry in overview readback");
            rig.Skin.forceRenderingOff = false;
            int pixels = Read();
            Require(pixels > 512 && pixels < size * size * 3 / 4, "Unexpected preview coverage " + pixels);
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

    internal static void Run(Profile p, GameObject prefab, string[] paths, Mesh[] parts) {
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
                pixels = Draw(rig);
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
