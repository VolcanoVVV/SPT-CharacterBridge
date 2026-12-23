using System;
using System.IO;
using CharacterBridge;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class GearPassTests
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidDataException("Gear pass " + detail);
    }

    internal static void Run()
    {
        using var pass = new GearPass(AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-gear.bundle")));
        var camera = new GameObject("Gear").AddComponent<Camera>();
        var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var surface = item.GetComponent<MeshRenderer>();
        var original = new Material(Shader.Find("Standard"))
            { name = "chest_plate", mainTexture = Texture2D.whiteTexture, color = new Color(.6f, .18f, .13f) };
        var lens = new Material(original) { name = "sight_lens" };
        var old = RenderTexture.active;
        var target = RenderTexture.GetTemporary(96, 96, 24, RenderTextureFormat.ARGB32);
        var pixels = new Texture2D(96, 96, TextureFormat.RGBA32, false);
        try
        {
            camera.enabled = camera.allowMSAA = camera.allowHDR = false;
            camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            camera.orthographicSize = 1;
            camera.cullingMask = 1 << 26;
            camera.renderingPath = RenderingPath.DeferredShading;
            item.layer = 26;
            item.transform.position = Vector3.forward * 3;
            surface.sharedMaterial = original;
            var options = new GearPass.Options();
            var light = new GearPass.Frame { direction = Vector3.back, color = Color.white, energy = 1 };
            Color32[] Read()
            {
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 96, 96), 0, 0, false);
                pixels.Apply(false);
                return pixels.GetPixels32();
            }
            void Draw(string mode, int expected)
            {
                options.mode = mode;
                pass.Begin(camera, 2);
                pass.Subject(options, default, light, 1, false);
                pass.Draw(surface, GearPass.Group.Wear);
                pass.Draw(surface, GearPass.Group.Wear);
                pass.Commit();
                Check(pass.Draws == expected && pass.Attached == expected &&
                    camera.commandBufferCount == expected, mode + " draws " + pass.Draws);
            }
            Draw(GearPass.Original, 0);
            var baseline = Read();
            foreach (var mode in new[] { GearPass.Fill, GearPass.Semi, GearPass.Toon })
            {
                Draw(mode, 1);
                var frame = Read();
                int changed = 0;
                for (int i = 0; i < frame.Length; ++i)
                {
                    var a = frame[i];
                    var b = baseline[i];
                    if (Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b) > 6) ++changed;
                    Check(a.a == b.a && !(a.r > 245 && a.b > 245 && a.g < 8), "alpha or shader");
                }
                Check(changed > 1000 && changed < 2700, mode + " pixels=" + changed);
                Check(surface.sharedMaterial == original, "source material changed");
                if (mode == GearPass.Fill) pass.End(camera);
                else { Check(pass.Hits == 1, "material cache"); pass.Recover(); }
                Check(camera.commandBufferCount == 0, "camera still owns a buffer");
            }
            surface.forceRenderingOff = true;
            Draw(GearPass.Semi, 0);
            surface.forceRenderingOff = false;
            surface.sharedMaterial = lens;
            Draw(GearPass.Toon, 0);
            Check(pass.Skipped == 1, "opaque lens");
            using (var eyewear = LensPass.FromBundle(AssetBundle.LoadFromFile(
                Path.GetFullPath("../Build/ClientResources/characterbridge-lens.bundle"))))
            {
                var group = new System.Collections.Generic.HashSet<Renderer> { surface };
                // Built-in deferred rendering requires a perspective camera.
                camera.orthographic = false;
                camera.fieldOfView = 40;
                Check(camera.actualRenderingPath == RenderingPath.DeferredShading,
                    "expected a deferred fixture, got " + camera.actualRenderingPath);
                eyewear.Begin(camera, group);
                Check(!eyewear.Attached && surface.sharedMaterial == lens, "unrecognized lens was modified");
                lens.shader = Shader.Find("Transparent/DepthZwriteDithered");
                lens.mainTexture = Texture2D.whiteTexture;
                lens.SetFloat("_OpacityScale", .8f);
                lens.SetFloat("_Tinted", 1);
                Check(LensPass.IsLens(lens), "missing lens fixture");
                var native = Read();
                eyewear.Begin(camera, group);
                Check(eyewear.Busy && eyewear.Attached && surface.sharedMaterial != lens,
                    $"lens pass absent count={eyewear.Count} path={camera.actualRenderingPath}");
                var continuous = Read();
                int changed = 0;
                for (int i = 0; i < native.Length; i++) if (!native[i].Equals(continuous[i])) changed++;
                Check(changed > 1000, "lens unchanged " + changed);
                eyewear.End(camera);
                Check(surface.sharedMaterial == lens && !eyewear.Busy, "lens restoration");
                eyewear.Detach();
                Check(camera.commandBufferCount == 0, "lens leaked");
                eyewear.Begin(camera, group);
                surface.sharedMaterial = original;
                eyewear.End();
                Check(surface.sharedMaterial == original, "lens overwrote a replacement");
                eyewear.Detach();
                Debug.Log("WORKSHOP LENS pixels=" + changed);
                Debug.Log("WORKSHOP LENS PASS");
                camera.orthographic = true;
            }
            surface.sharedMaterial = original;
            item.transform.position += Vector3.right * 8;
            Draw(GearPass.Semi, 0);
            Debug.Log("WORKSHOP GEAR PASS");
        }
        finally
        {
            pass.Recover();
            camera.targetTexture = null;
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(item);
            Object.DestroyImmediate(original);
            Object.DestroyImmediate(lens);
            Object.DestroyImmediate(pixels);
            Object.DestroyImmediate(camera.gameObject);
        }
    }
}
