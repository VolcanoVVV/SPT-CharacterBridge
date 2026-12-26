using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using CharacterBridge;
using Object = UnityEngine.Object;

internal static class PreviewStageTests {
    // Optional synchronized microbenchmark. This includes submission, GPU work
    // and one readback per block, and never substitutes for a game frame time.
    static void MeasureResolve(string id, Shader shader, RenderTexture input, RenderTexture target,
                               Material original, ResolveArea area, bool rgb) {
        if (Environment.GetEnvironmentVariable("CB_RESOLVE_BENCH") != "1") return;
        const int iterations = 16;
        var previous = RenderTexture.active;
        var read = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        var clipped = new Material(shader);
        using var full = new UnityEngine.Rendering.CommandBuffer();
        using var local = new UnityEngine.Rendering.CommandBuffer();
        try {
            clipped.SetFloat("_WriteMask", rgb ? 14 : 15);
            int property = Shader.PropertyToID("_CBResolveInsets");
            var insets = area.Insets(input.width, input.height);
            for (int k = 0; k < iterations; ++k) {
                full.Blit(input, target, original, 1);
                local.SetGlobalVector(property, insets);
                local.Blit(input, target, clipped, 4);
                local.SetGlobalVector(property, Vector4.zero);
            }
            var timer = new System.Diagnostics.Stopwatch();
            double Block(UnityEngine.Rendering.CommandBuffer commands) {
                timer.Restart();
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                timer.Stop();
                return timer.Elapsed.TotalMilliseconds / iterations;
            }
            var a = new List<double>();
            var b = new List<double>();
            for (int i = -3; i < 12; ++i) {
                double a1 = Block(full), b1 = Block(local), b2 = Block(local), a2 = Block(full);
                if (i < 0) continue;
                a.Add(a1); a.Add(a2); b.Add(b1); b.Add(b2);
            }
            double Median(List<double> values) {
                values.Sort();
                return (values[values.Count / 2 - 1] + values[values.Count / 2]) * .5;
            }
            Debug.Log($"CB RESOLVE BENCH {id} {SystemInfo.graphicsDeviceName} blocks={a.Count} iterations={iterations} full={Median(a):F5} ms shader={Median(b):F5} ms");
        } finally {
            RenderTexture.active = previous;
            Object.DestroyImmediate(clipped);
            Object.DestroyImmediate(read);
        }
    }
    // Prove actual raster coverage independently of the projected CPU counter.
    static void CheckLocalShader(Shader shader, string id) {
        const int w = 128, h = 96;
        var previous = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
        var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var material = new Material(shader);
        using var commands = new UnityEngine.Rendering.CommandBuffer();
        try {
            material.SetVector("_Settings", Vector4.zero);
            int property = Shader.PropertyToID("_CBResolveInsets");
            var bounds = new ResolveArea(16, 24, 80, 84);
            foreach (int pass in new[] { 0, 4 }) {
                foreach (bool cropped in new[] { true, false }) {
                    material.SetFloat("_WriteMask", pass == 4 ? 14 : 15);
                    commands.Clear();
                    commands.SetRenderTarget(rt);
                    commands.ClearRenderTarget(false, true, Color.clear);
                    if (cropped) commands.SetGlobalVector(property, bounds.Insets(w, h));
                    commands.Blit(Texture2D.whiteTexture, rt, material, pass);
                    if (cropped) commands.SetGlobalVector(property, Vector4.zero);
                    Graphics.ExecuteCommandBuffer(commands);
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                    var pixels = read.GetRawTextureData<Color32>();
                    int writes = 0, errors = 0;
                    for (int i = 0; i < pixels.Length; ++i) {
                        int x = i % w, y = i / w;
                        bool inside = !cropped || (16 <= x && x < 80 && 24 <= y && y < 84);
                        var px = pixels[i];
                        if (px.r > 0) ++writes;
                        if (px.r != (inside ? 255 : 0) || px.a != (inside && pass == 0 ? 255 : 0)) ++errors;
                    }
                    Require(errors == 0, $"Local pass={pass} cropped={cropped} writes={writes} errors={errors}");
                }
            }
            Debug.Log($"LOCAL RESOLVE PASS {id} coverage={bounds.Pixels}/{w*h} masks=RGB,RGBA");
        } finally {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(read);
        }
    }
    // The SPT manifest uses the CRC of the raw bundle, not Unity's decompressed CRC.
    internal static uint RawCrc(string id) {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++) {
            uint value = i;
            for (int bit = 0; bit < 8; bit++) value = (value >> 1) ^ ((value & 1) != 0 ? 0xEDB88320u : 0);
            table[i] = value;
        }
        var path = Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"), "SPT_Runtime/user/mods/Volcano-" + id,
            "bundles/characterbridge", id.ToLowerInvariant() + ".bundle");
        using var file = File.OpenRead(path);
        var block = new byte[65536];
        uint crc = uint.MaxValue;
        int count;
        while ((count = file.Read(block, 0, block.Length)) != 0)
            for (int i = 0; i < count; ++i) crc = table[(byte)(crc ^ block[i])] ^ (crc >> 8);
        return ~crc;
    }
    // Fail after real commands have been submitted to the camera, not before creation.
    sealed class BrokenAppend : IPortraitTarget {
        internal PreviewStage stage;
        internal int collected, detached, finished, independent;
        public bool Collect(Camera camera) { collected++; return stage.Collect(camera); }
        public bool Draw(Camera camera, Portrait.Batch group) {
            if (!stage.Draw(camera, group)) return false;
            if (group != null) throw new InvalidOperationException("injected append failure");
            independent++;
            return true;
        }
        public void Detach(Camera camera) { detached++; stage.Effect.Detach(camera); }
        public void Finish(Camera camera) { finished++; stage.Finish(camera); }
        public void Fault(Camera camera, Exception error) { throw new Exception("Unexpected target failure", error); }
    }

    sealed class Fitting : PreviewStage.IEquipment {
        readonly Rig rig;
        internal Camera current;
        internal int poses, begins, ends, releases;
        internal Fitting(Rig rig) { this.rig = rig; }
        public void Pose(float delta) { ++poses; rig.UpdatePose(); }
        public void Before(Camera camera) {
            Require(!current && releases == 0, "Overlapping equipment pass");
            current = camera;
            ++begins;
        }
        public void After(Camera camera) {
            Require(current == camera && releases == 0, "Unexpected equipment pass");
            ++ends;
            Restore();
        }
        public void Restore() { current = null; }
        public void Dispose() { Restore(); ++releases; }
    }

    static void Require(bool ok, string message) {
        if (!ok) throw new InvalidDataException(message);
    }

    // Verify the actual per-instance Portrait copies. A value on a Toon
    // template alone would leave the character on screen unchanged.
    static void Controls(Profile profile, PreviewStage stage) {
        var skin = stage.Snapshots().Single().rig.Skin;
        var paint = stage.Effect.InstancePaint(skin);
        int count = 0;
        foreach (var control in profile.art.role?.controls ?? Array.Empty<RoleControl>()) {
            if (control.target == "eyeMotion" || control.target == "ambientRotation") continue;
            bool vector = control.target == "vector";
            int channel = vector ? "xyzw".IndexOf(control.channel[0]) : 0;
            var indices = Enumerable.Range(0, paint.Length).Where(control.Matches).ToArray();
            Require(indices.Length == 1 + (control.also?.Length ?? 0), "Missing paint slot " + control.id);
            Vector4 Read(int index) {
                var material = paint[index];
                Require(material.HasProperty(control.property), "Missing portrait property " + control.id);
                return vector ? material.GetVector(control.property) :
                    new Vector4(material.GetFloat(control.property), 0, 0, 0);
            }
            var original = indices.Select(Read).ToArray();
            try {
                foreach (float value in new[] { control.max, control.min, control.value }) {
                    stage.Effect.SetControl(control, value);
                    for (int i = 0; i < indices.Length; ++i) {
                        var expected = original[i];
                        expected[channel] = value;
                        Require(Read(indices[i]) == expected, "Portrait channel mismatch " + control.id);
                    }
                }
            }
            finally {
                for (int i = 0; i < indices.Length; ++i)
                    control.Apply(paint[indices[i]], original[i][channel]);
            }
            count++;
        }
        Debug.Log($"WORKSHOP MATERIAL PASS {profile.id} channels={count}");
    }

    static void SpeechChecks(Profile p, SkinnedMeshRenderer skin) {
        var input = new SceneSpeech(skin, p.art.role?.performance);
        Require(input.Available, "No speech shapes " + p.id);
        var audio = new float[1024];
        Require(input.Analyze(audio, 48000, 1).Sum == 0, "Silence moved mouth");
        for (int i = 0; i < audio.Length; ++i) {
            float t = i * (2 * Mathf.PI / 48000);
            audio[i] = .06f * Mathf.Sin(800 * t) + .04f * Mathf.Sin(1400 * t);
        }
        var vowel = input.Analyze(audio, 48000, 1);
        Require(vowel.a > .5f && vowel.Sum <= 1.001f &&
            SceneSpeech.Strongest(vowel, default).a == vowel.a &&
            SceneSpeech.Strongest(default, vowel).a == vowel.a, "Phrase spectrum " + vowel.a);
        var sourceMesh = skin.sharedMesh;
        var empty = new Mesh();
        try {
            skin.sharedMesh = empty;
            Require(!input.Available, "Stale speech after mesh removal");
            var delayed = new SceneSpeech(skin, p.art.role?.performance);
            skin.sharedMesh = sourceMesh;
            Require(delayed.Available && input.Available, "Speech route remained disabled after mesh swap");
        } finally {
            skin.sharedMesh = sourceMesh;
            Object.DestroyImmediate(empty);
        }
        var replacement = Object.Instantiate(sourceMesh);
        try {
            skin.sharedMesh = replacement;
            for (int i = 0; i < 5; ++i) input.Apply(vowel, .016f, .8f);
            float peak = Enumerable.Range(0, replacement.blendShapeCount).Max(skin.GetBlendShapeWeight);
            Require(peak > .01f, "Speech mesh rebind failed " + p.id);
        } finally {
            input.Reset();
            skin.sharedMesh = sourceMesh;
            Object.DestroyImmediate(replacement);
        }
        var mesh = new Mesh();
        var original = Enumerable.Range(0, skin.sharedMesh.blendShapeCount).Select(skin.GetBlendShapeWeight).ToArray();
        try {
            skin.BakeMesh(mesh);
            var rest = mesh.vertices;
            float Change() {
                skin.BakeMesh(mesh);
                var vertices = mesh.vertices;
                float peak = 0;
                for (int i = 0; i < vertices.Length; i++)
                    peak = Mathf.Max(peak, Vector3.Distance(vertices[i], rest[i]));
                return peak;
            }
            foreach (int hz in new[] { 30, 60, 120 }) {
                for (int i = 0; i < hz/2; i++) input.Apply(vowel, 1f/hz, .8f);
                float move = Change();
                input.Reset();
                float error = Change();
                Require(move > .00001f && error < .000001f, $"No speech deformation {p.id} {move} / {error}");
                Debug.Log($"WORLD SPEECH PASS {p.id} hz={hz} move={move:F6} reset={error:F6}");
            }
            var opening = new FacePose(sourceMesh, p.art.role?.performance).channels.Find(c=>c.key=="open");
            Require(opening!=null,"Speech jaw unmapped");
            foreach(var pair in new[]{(800,1400),(320,2550),(350,900),(550,2100),(600,985)}){
                for(int i=0;i<audio.Length;i++){
                    float t=i*(2*Mathf.PI/48000);
                    audio[i]=.016f*Mathf.Sin(pair.Item1*t)+.01f*Mathf.Sin(pair.Item2*t);
                }
                var syllable=input.Analyze(audio,48000,1);
                for(int frame=0;frame<10;frame++)input.Apply(syllable,1f/60,.8f);
                float jaw=skin.GetBlendShapeWeight(opening.shape)-original[opening.shape];
                float shift=Change();
                Require(jaw>1&&shift>.00001f&&input.Contribution>5,"Quiet vowel "+p.id+" "+pair+" jaw="+jaw+" move="+shift);
                Debug.Log($"PHRASE PASS {p.id} tone={pair} jaw={jaw:F2} movement={shift*1000:F3}mm");
                input.Reset();
                Require(Change()<.000001f,"Phrase release "+p.id);
            }
            input.Apply(vowel, 1f/30, 0);
            Require(Change() < .000001f, "Muted speech");
            input.Apply(vowel, .05f, 1);
            int changed = Enumerable.Range(0, original.Length).First(i => Mathf.Abs(skin.GetBlendShapeWeight(i)-original[i]) > .01f);
            skin.SetBlendShapeWeight(changed, 7.25f);
            input.Reset();
            Require(skin.GetBlendShapeWeight(changed) == 7.25f, "Overwrote an external expression");
            skin.SetBlendShapeWeight(changed, original[changed]);
            for (int i = 0; i < 5; ++i) input.Apply(input.Analyze(audio, 48000, 1), .016f, 1);
            long prior = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; ++i) input.Apply(input.Analyze(audio, 48000, 1), .016f, 1);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - prior;
            Require(allocated == 0, "Speech allocations " + allocated);
            Debug.Log("SPEECH ALLOC PASS " + p.id + " 120 updates=0");
        } finally {
            input.Reset();
            Object.DestroyImmediate(mesh);
        }
    }

    static void SceneChecks(Profile p, PreviewStage scene, Camera camera) {
        const UnityEngine.Rendering.CameraEvent heat = UnityEngine.Rendering.CameraEvent.AfterGBuffer;
        const UnityEngine.Rendering.CameraEvent late = UnityEngine.Rendering.CameraEvent.AfterImageEffects;
        scene.Effect.Detach(camera);
        var count = camera.commandBufferCount;
        var source = new SceneWeather();
        try {
            camera.orthographic = false;
            camera.allowHDR = true;
            Require(camera.actualRenderingPath == RenderingPath.DeferredShading, "No deferred test camera");
            var cycle = new[] { Portrait.Vision.Visible, Portrait.Vision.Night, Portrait.Vision.Thermal, Portrait.Vision.Visible };
            foreach (var mode in cycle) {
                Require(scene.Collect(camera) && scene.Draw(camera, null, mode), "Sensor input " + mode + " " + scene.Effect.Status);
                scene.Finish(camera);
                var input = camera.GetCommandBuffers(heat);
                Require((mode == Portrait.Vision.Thermal) == input.Any(c => c.name == "CharacterBridge thermal input"),
                    "Thermal G-buffer stage " + mode);
                Require((mode == Portrait.Vision.Visible) == (camera.GetCommandBuffers(late).Length != 0),
                    "Late resolve over sensor " + mode);
                camera.Render();
                scene.After(camera);
                if (mode == Portrait.Vision.Thermal) {
                    scene.Tick(1f/60);
                    Require(!camera.enabled && scene.Effect.HasCapture(camera) && !scene.Effect.HasView(camera) &&
                        scene.Collect(camera) && scene.Draw(camera, null, mode), "Lost manually rendered scope");
                    scene.Finish(camera);
                    var again = camera.GetCommandBuffers(heat);
                    Require(again.Length == input.Length && again.Count(c => c.name == "CharacterBridge thermal input") == 1,
                        "Thermal command accumulation");
                    camera.Render();
                    scene.After(camera);
                }
            }
            scene.Effect.Detach(camera);
            Require(camera.commandBufferCount == count, "Sensor buffers retained");
            Debug.Log("WORLD SENSOR PASS " + p.id);

            var rig = scene.Snapshots().Single().rig;
            var priorLighting = Portrait.lighting;
            var priorObserver = Portrait.ObserveLight;
            try {
                Portrait.SetLighting(new LightingRig());
                Portrait.LightReport observed = default;
                Portrait.ObserveLight = item => observed = item;
                foreach (var active in new[]{true,false}) {
                    observed = default;
                    scene.Effect.SetPerformanceLight(rig.Skin,active);
                    Require(scene.Collect(camera) && scene.Draw(camera,null), "Dance light draw");
                    scene.Finish(camera);
                    camera.Render();
                    scene.After(camera);
                    Require(observed.camera == camera && !observed.preview &&
                        (observed.path == "Performance") == active, "Dance light isolation " + observed.path);
                }
                Debug.Log("WORLD DANCE LIGHT PASS " + p.id);
            } finally {
                scene.Effect.SetPerformanceLight(rig.Skin,false);
                Portrait.ObserveLight = priorObserver;
                Portrait.SetLighting(priorLighting);
                scene.Effect.Detach(camera);
            }
            var contact = scene.Effect.Soles(rig.Skin);
            Require(contact != null && contact.Ready, "No foot probes");
            int samples = 0;
            scene.Probe = sole => { ++samples; return sole.y + .06f; };
            scene.Weather = source;
            var rain = Climate.Sample(true, true, false, 1, .01f, 0, 12, 2, -1, .5f, 41);
            source.Publish(rain, 3, 10);
            scene.Tick(1f/60);
            Require(samples == 2 && contact.left.amount == 1 && contact.right.amount == 1, "Missing live foot contact " + samples);
            Require(source.Drift == new Vector3(6, 0, -3), "Rain wind coordinates");
            var air = new Portrait.RainAir();
            var wind = air.Sample(Vector3.zero, 1, 0, source.Drift, source.Movement);
            source.Wind = false;
            var move = air.Sample(Vector3.right*.1f, 1.1f, 0, source.Drift, source.Movement);
            source.Movement = false;
            Require(wind.x > 0 && wind.z < 0 && move.x < 0 && move.z == 0 &&
                air.Sample(Vector3.right, 1.2f, 0, source.Drift, source.Movement) == Vector3.zero, "Rain controls");
            source.Publish(rain, 3, 10.25f);
            scene.Tick(1f/60);
            var paint = scene.Effect.InstancePaint(rig.Skin);
            var wet = paint.First(m => m.HasProperty("_Wet"));
            float amount = wet.GetFloat("_Wet");
            Require(amount > 0 && samples == 2, "Material rainfall or duplicate probe");
            scene.Tick(1f/60);
            Require(wet.GetFloat("_Wet") == amount, "Duplicate weather advance");
            var snow = Climate.Sample(true, true, true, .75f, .01f, 0, -3, 0, 0, 0, 42);
            source.Publish(snow, 0, 11);
            scene.Tick(1f/60);
            Require(wet.GetFloat("_Wet") == 0 && Portrait.WeatherSample.Snow == .75f, "World epoch or winter reset");
            Debug.Log($"WORLD WEATHER PASS {p.id} wet={amount:F5} probes={samples}");
        } finally {
            scene.Probe = null;
            scene.Weather = null;
            source.Clear();
            scene.Effect.Detach(camera);
            camera.orthographic = true;
            camera.allowHDR = false;
        }
    }

    internal static void Run(Profile p, AssetBundle pack, RigAssets assets, Shader shader, List<SkinnedMeshRenderer> parts) {
        var head = parts.Single(x => x.sharedMesh.name == p.id + "_head");
        var camera = new GameObject("OneShot").AddComponent<Camera>();
        var target = RenderTexture.GetTemporary(384, 384, 24, RenderTextureFormat.ARGB32);
        var original = RenderTexture.active;
        var image = new Texture2D(384, 384, TextureFormat.RGBA32, false);
        var baked = new Mesh();
        var oldLayers = parts.Select(s => s.gameObject.layer).ToArray();
        var oldBounds = parts.Select(s => s.localBounds).ToArray();
        var materials = parts.Select(s => s.sharedMaterials).ToArray();
        var errors = new List<string>();
        bool? allow = false;
        using var resources = new PortraitResources(part => AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-" + part.ToLowerInvariant() + ".bundle")));
        try {
            resources.LoadEyes(errors.Add);
            resources.Activate();
            var style = new PortraitStyle();
            style.Apply(resources.Contour, 1);
            CheckLocalShader(resources.Contour, p.id);
            OverviewMotion bound = null;
            using var stage = new PreviewStage(p, pack, assets, assets.Avatar.sharedMaterials, shader, 0,
                new EyeSettings(), new GazeSettings(), skin => parts.Contains(skin) ? allow : false, motion => bound = motion, message => {
                    if (!message.StartsWith("Portrait ") && !message.StartsWith("Preview rig ")) errors.Add(message);
                    Debug.Log(message);
                });
            style.Apply(stage.Effect);
            var probes = new List<string>();
            stage.Trace = probes.Add;
            var fittings = new List<Fitting>();
            stage.Fit = rig => {
                var item = new Fitting(rig);
                fittings.Add(item);
                return item;
            };
            camera.enabled = false;
            camera.allowMSAA = camera.allowHDR = false;
            camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.09f, .12f, .15f);
            camera.orthographic = true;
            camera.renderingPath = RenderingPath.DeferredShading;
            foreach (var part in parts) {
                part.gameObject.layer = part == head ? 22 : 23;
                part.localBounds = new Bounds(Vector3.zero, Vector3.one * 8);
            }
            camera.cullingMask = 1 << 22;
            head.BakeMesh(baked);
            baked.RecalculateBounds();
            var focus = head.transform.TransformPoint(baked.bounds.center);
            float extent = baked.bounds.extents.magnitude;
            Require(extent > .01f && extent < 5f, "Invalid head bounds " + extent);
            camera.transform.position = focus + Vector3.forward * 4;
            camera.transform.rotation = Quaternion.LookRotation(Vector3.back);
            camera.orthographicSize = extent;
            Color32[] Read(string name) {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 384, 384), 0, 0, false);
                image.Apply(false);
                if (name != null) File.WriteAllBytes("../" + p.id + "-" + name + ".png", image.EncodeToPNG());
                return image.GetPixels32();
            }
            var originalFrame = Read("HeadHost");
            int count = 0;
            var batch = new Portrait.Batch();
            bool shared = false, inject = false;
            var pass = new PortraitPass();
            var broken = new BrokenAppend { stage = stage };
            var participants = new Dictionary<string, BrokenAppend> { { p.id, broken } };
            Exception failure = null;
            void Before(Camera cam) {
                if (inject && cam == camera) {
                    pass.Run(participants, camera, batch, error => failure = error);
                    return;
                }
                batch.Reset();
                if (cam == camera && stage.Prepare(cam, shared ? batch : null)) count++;
            }
            void After(Camera cam) { if (cam == camera) stage.After(cam); }
            Camera.onPreCull += Before;
            Camera.onPostRender += After;
            try {
                stage.Observe(head);
                var portrait = Read("HeadPortrait");
                Require(probes.Any(x => x.StartsWith("Portrait capture ")) && stage.Effect.PreviewCapture(camera),
                    "Missing one-shot capture " + string.Join("; ", probes));
                int changed = portrait.Zip(originalFrame, (a,b) => Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)).Count(x => x > 15);
                Require(count == 1 && stage.Effect.LastHosts == 1 && stage.Actors == 0 && changed > 200,
                    $"Missing one-shot head {p.id} count={count} hosts={stage.Effect.LastHosts} pixels={changed} status={stage.Effect.Status} errors={string.Join(",",errors)}");
                Require(!portrait.Any(c => c.r > 245 && c.b > 245 && c.g < 8), "Head shader error");
                if (p.id == "Daniya" || p.id == "Perlica") {
                    int lit = portrait.Count(c => c.r + 2 * c.g + c.b >= 480);
                    int bright = portrait.Count(c => c.r + 2 * c.g + c.b >= 640);
                    Debug.Log($"PREVIEW LIGHT {p.id} lit={lit} bright={bright}");
                    Require(lit > 1500 && bright > 150, "Pilot head missing lit surfaces " + p.id);
                }
                int buffers = camera.commandBufferCount;
                inject = true;
                var recovered = Read("HeadRecovered");
                inject = false;
                int differences = portrait.Zip(recovered, (a,b) => !a.Equals(b)).Count(x => x);
                Require(failure?.Message == "injected append failure" && broken.collected == 1 &&
                    broken.detached == 1 && broken.independent == 1 && broken.finished == 1 &&
                    batch.Active == 0 && buffers > 0 && camera.commandBufferCount == buffers && differences == 0,
                    $"Portrait fallback {p.id} pixels={differences} buffers={buffers}/{camera.commandBufferCount} error={failure}");
                Debug.Log($"PORTRAIT RECOVERY PASS {p.id} differences={differences} buffers={buffers}");
                var alternate = new GameObject("Thumbnail").AddComponent<Camera>();
                var small = RenderTexture.GetTemporary(128, 128, 24, RenderTextureFormat.ARGB32);
                try {
                    alternate.CopyFrom(camera);
                    alternate.enabled = false;
                    alternate.targetTexture = small;
                    alternate.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
                    Require(stage.Prepare(alternate), "Missing second preview");
                    alternate.Render();
                    stage.After(alternate);
                    Require(stage.Effect.HasView(camera) && stage.Effect.HasView(alternate) &&
                            stage.Effect.ReadWork(alternate, out _, out var area) && area == 128 * 128,
                            "Cameras did not keep independent targets");
                    alternate.cullingMask = 0;
                    Require(!stage.Prepare(alternate) && stage.Effect.HasView(camera) &&
                            alternate.commandBufferCount == 0, "Thumbnail cleanup detached the primary view");
                } finally {
                    stage.Effect.Detach(alternate);
                    alternate.targetTexture = null;
                    Object.DestroyImmediate(alternate.gameObject);
                    RenderTexture.ReleaseTemporary(small);
                }
                camera.cullingMask = 0;
                camera.Render();
                Require(count == 1 && !stage.Effect.HasView(camera), "Layer leak");
                camera.cullingMask = 1 << 22;
                head.forceRenderingOff = true;
                camera.Render();
                Require(count == 1 && !stage.Effect.HasView(camera), "Hidden head leaked");
                head.forceRenderingOff = false;
                head.gameObject.SetActive(false);
                camera.Render();
                Require(stage.Hosts == 0 && !stage.Effect.HasView(camera), "Pooled icon still tracked");
                head.gameObject.SetActive(true);
                camera.Render();
                Require(count == 2 && stage.Effect.LastHosts == 1, "Missed reactivated icon");
                var mesh = head.sharedMesh;
                head.sharedMesh = baked;
                camera.Render();
                Require(count == 2 && stage.Hosts == 0, "A pooled vanilla mesh inherited the old role");
                head.sharedMesh = mesh;
                foreach (var part in parts) {
                    part.gameObject.layer = 22;
                    stage.Observe(part);
                }
                camera.transform.position = parts[0].rootBone.position + Vector3.forward * 4;
                camera.orthographicSize = 1.65f;
                stage.Tick(1f / 60);
                var hosts = Read("AccountPortrait");
                Require(stage.Effect.LastHosts == 3 && stage.Actors == 0 && hosts.Any(x => !x.Equals(hosts[0])),
                    "Incomplete account preview " + stage.Effect.LastHosts);
                allow = null;
                shared = true;
                stage.Observe(head, true);
                stage.Tick(1f / 60);
                parts[1].forceRenderingOff = true;
                stage.Prepare(camera);
                Require(parts.All(s => s.forceRenderingOff) && stage.Actors == 0, "Host flashed while loading");
                stage.After(camera);
                Require(parts[1].forceRenderingOff && !head.forceRenderingOff, "Guard changed prehidden host");
                parts[1].forceRenderingOff = false;
                stage.Prepare(camera);
                stage.Restore();
                Require(parts.All(s => !s.forceRenderingOff), "Leaked assembly guard");
                // Completion can happen after LateUpdate with no new skin event.
                allow = true;
                camera.Render();
                Debug.Log("WORKSHOP FIRST CAMERA PASS " + p.id);
                Controls(p, stage);
                Require(bound != null && (p.art.role?.performance == null || bound.Performance != null), "Missing PMX player");
                if (p.secondary?.Length > 0) Require(bound.Secondary != null, "Missing secondary motion");
                if (RoleModule.Find(p.id) != null) {
                    var actor = stage.Snapshots().Single().rig;
                    Require(actor.motion != null, "Local solver missing for " + p.id);
                    if (p.id == "Perlica")
                        foreach (string key in new[] { "CB_Shoulder_L", "CB_Shoulder_R", "CB_Collar_L", "CB_Collar_R" })
                            Require(actor.Skin.sharedMesh.GetBlendShapeIndex(key) >= 0 &&
                                    assets.Avatar.sharedMesh.GetBlendShapeIndex(key) < 0, "Missing or leaked coat shape " + key);
                    Debug.Log("WORKSHOP EXTENSION PASS " + p.id);
                }
                float phase = bound.Performance?.Phase ?? 0;
                stage.Restore();
                stage.Tick(1f / 60);
                if (bound.Performance != null) Require(bound.Performance.Phase != phase, "PMX clock stalled");
                Debug.Log($"WORKSHOP MOTION PASS {p.id} pmx={bound.Performance != null} secondary={bound.Secondary?.Count ?? 0}");
                Require(stage.Actors == 1 && stage.Effect.LastHosts == 0 && stage.Effect.LastDraws == 1,
                    "Double draw or missing full preview " + string.Join(",", errors));
                Require(parts.All(s => s.forceRenderingOff), "Host not suppressed");
                Require(fittings.Count == 1 && fittings[0].poses > 0 && fittings[0].begins == 1 &&
                    fittings[0].ends == 1, "Missing actor equipment callbacks");
                // A menu poser may animate its hands after our LateUpdate.
                // The first eligible camera must see that final sample, and
                // another render must not advance the pose or animation clock.
                stage.SamplePreviewAtCull = true;
                stage.Restore();
                int poses = fittings[0].poses;
                stage.Tick(1f / 60);
                Require(fittings[0].poses == poses, "Early preview sample");
                var maskBefore = camera.cullingMask;
                camera.cullingMask = 0;
                camera.Render();
                Require(fittings[0].poses == poses, "Unrelated camera consumed a preview pose");
                camera.cullingMask = maskBefore;
                var liveRig = stage.Snapshots().Single().rig;
                var sourceWrist = parts.SelectMany(part => part.bones).First(b => b && b.name == "Base HumanRPalm");
                var name = p.joints.Single(j => j.driver == "Base HumanRPalm").source;
                var displayWrist = liveRig.Skin.bones.First(b => b && b.name == name);
                var priorWrist = sourceWrist.localRotation;
                var priorDisplay = displayWrist.rotation;
                sourceWrist.localRotation *= Quaternion.Euler(24,37,18);
                camera.Render();
                var drawn = displayWrist.rotation;
                camera.Render();
                Require(fittings[0].poses == poses+1 && Quaternion.Angle(priorDisplay,drawn)>20 &&
                    Quaternion.Angle(drawn,displayWrist.rotation)<.1f,"Stale or double preview pose");
                sourceWrist.localRotation = priorWrist;
                Debug.Log("PREVIEW LATE POSE PASS " + p.id);
                // Sample the exact gap Unity can use for skinning. A post-cull
                // weight check alone also passes when every frame renders neutral.
                var previousFace = bound.Presentation.Face;
                var manual = new FacePose(liveRig.Skin.sharedMesh, p.art.role?.performance);
                var mouth = manual.channels.FirstOrDefault(c => c.key == "open");
                if (mouth != null && p.art.role?.gaze != null) {
                    var neck = liveRig.Skin.bones.First(b => b && b.name == p.art.role.gaze.head);
                    bound.Presentation.Face = manual;
                    manual.selected = true;
                    foreach (int hz in new[] { 30, 60, 120 }) {
                        foreach (float input in new[] { 1f, 0f }) {
                            mouth.value = input;
                            for (int step = 0; step < hz / 5; ++step) {
                                stage.Restore();
                                stage.Tick(1f / hz);
                                camera.Render();
                            }
                            float weight = liveRig.Skin.GetBlendShapeWeight(mouth.shape);
                            var held = neck.localRotation;
                            stage.Restore();
                            stage.Tick(1f / hz);
                            Require(Mathf.Abs(liveRig.Skin.GetBlendShapeWeight(mouth.shape) - weight) < .01f &&
                                Quaternion.Angle(held, neck.localRotation) < .1f, "Pose lost before skinning " + p.id);
                            Require(input > 0 ? weight > 98 : weight < 2, "Mouth did not follow control " + weight);
                            camera.Render();
                            Debug.Log($"PREVIEW RETAIN PASS {p.id} hz={hz} input={input} weight={weight:F2}");
                        }
                    }
                    bound.Presentation.Face = previousFace;
                }
                // Loading keeps the menu camera, body and its three drivers alive
                // while the previous scene and its unparented clones are unloaded.
                stage.Restore();
                stage.Tick(1f / 60);
                var priorFit = fittings.Last();
                var outgoing = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
                try {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(liveRig.Model, outgoing);
                } finally {
                    Require(UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(outgoing), "Unload preview scene");
                }
                Require(!liveRig.Model && parts.All(s => s && s.enabled), "Scene handoff fixture");
                camera.Render();
                Require(stage.Actors == 1 && stage.Effect.LastDraws == 1 && stage.Effect.LastHosts == 0 &&
                        parts.All(s => s.forceRenderingOff),
                    $"Scene handoff lost display rig actors={stage.Actors} hosts={stage.Effect.LastHosts}");
                Require(priorFit.releases == 1 && fittings.Last() != priorFit && fittings.Last().poses == 1 &&
                    fittings.Last().begins == 1 && fittings.Last().ends == 1, "Scene handoff leaked equipment or missed pose");
                camera.Render();
                Require(fittings.Last().poses == 1 && stage.Snapshots().Single().rig.Showing,
                    "Rebuilt display pose advanced twice");
                stage.SamplePreviewAtCull = false;
                Debug.Log("PREVIEW HANDOFF PASS " + p.id);
                foreach (float scale in new[] { .8f, 1.15f, 1f }) {
                    var last = fittings.Last();
                    var countBefore = fittings.Count;
                    stage.Resize(scale);
                    stage.Tick(1f / 60);
                    Require(last.releases == 1 && fittings.Count == countBefore + 1,
                        "Previous equipment survived a resize");
                    camera.Render();
                    Require(stage.Actors == 1 && stage.Effect.LastDraws == 1 &&
                        stage.Effect.LastHosts == 0 && parts.All(s => s.forceRenderingOff),
                        "Preview size did not replace its owned rig " + scale);
                    stage.Resize(scale);
                    stage.Tick(1f / 60);
                    Require(fittings.Count == countBefore + 1, "Rebound unchanged size");
                }
                Debug.Log("WORKSHOP RESIZE PASS " + p.id);
                // Orthographic cameras never request the D3D11 scissor. Use a
                // perspective view with tight measured bounds so the optimized
                // path must actually crop, then simulate a stripped player.
                var skin = stage.Snapshots().Single().rig.Skin;
                var originalBounds = skin.localBounds;
                var position = camera.transform.position;
                var scissor = PortraitPlatform.Scissor;
                try {
                    skin.BakeMesh(baked);
                    baked.RecalculateBounds();
                    skin.localBounds = baked.bounds;
                    camera.orthographic = false;
                    camera.transform.position = skin.transform.TransformPoint(baked.bounds.center) - camera.transform.forward * 5;
                    camera.ResetProjectionMatrix();
                    Require(shared && batch.LocalComposite, "Missing shared camera fixture");
                    Require(Portrait.HasLocalResolve, "Missing local resolve in the Edge bundle");
                    string contract = stage.Effect.InstancePaint(skin)[0].GetTag("CBComposite", false, "");
                    bool canCrop = contract == "PremulRGB" || contract == "PremulRGBA" || contract == "EF30";
                    if (!canCrop) {
                        // A private pack without a verified stamp must not be reinterpreted.
                        PortraitPlatform.Scissor = false;
                        Read(null);
                        Require(stage.Effect.ResolveFor(camera) == Portrait.ResolveMode.Full, "Unknown composite cropped");
                        stage.Effect.SetCompositeContract(RawCrc(p.id));
                    }
                    Color32[] Composite(bool native, bool useLocal, out int work, out Portrait.ResolveMode mode) {
                        PortraitPlatform.Scissor = native;
                        batch.LocalComposite = useLocal;
                        var imagePixels = Read(null);
                        Require(batch.input.local == useLocal, "Unexpected local resolve decision");
                        Require(stage.Effect.ReadWork(camera, out _, out work) && stage.Effect.LastDraws == 1,
                            "Lost Portrait when switching resolve modes");
                        mode = stage.Effect.ResolveFor(camera);
                        return imagePixels;
                    }
                    camera.transform.position += camera.transform.up * .76f + camera.transform.right * .64f;
                    var full = Composite(false, false, out int fullArea, out var plain);
                    var gpu = Composite(false, true, out int shaderArea, out var fallback);
                    var cropped = Composite(true, true, out int smallArea, out var hardware);
                    var restored = Composite(false, false, out int restoredArea, out var reset);
                    int area = target.width * target.height;
                    Debug.Log($"CB CROP {p.id} tag={contract} shader={shaderArea}/{fallback} native={smallArea}/{hardware} full={fullArea} actualBounds={originalBounds} tight={skin.localBounds}");
                    Require(fullArea >= area && restoredArea == fullArea && reset == plain && plain == Portrait.ResolveMode.Full, "Resolve restore");
                    if (p.id == "Daniya" || p.id == "Perlica") {
                        Require(fallback == Portrait.ResolveMode.Shader && hardware == Portrait.ResolveMode.Scissor &&
                            shaderArea == smallArea && shaderArea < area * .8f, "Pilot did not exercise both crop paths");
                    }
                    Require(full.Count(x => x.r + 2 * x.g + x.b >= 384) > 100, "Unlit fallback");
                    int mismatches = 0;
                    for (int i = 0; i < full.Length; ++i)
                        if (!cropped[i].Equals(full[i]) || !gpu[i].Equals(full[i]) || !restored[i].Equals(full[i])) mismatches++;
                    Require(mismatches == 0, "Resolve changed visible pixels " + mismatches);
                    Debug.Log($"PORTRAIT SCISSOR PASS {p.id} cropped={smallArea} full={fullArea} differences={mismatches}");
                    // No bounds override. Render with the deployed rig's own bounds
                    // and a new target, keeping the actor away from the screen centre.
                    skin.localBounds = originalBounds;
                    PortraitPlatform.Scissor = false;
                    var center = skin.transform.TransformPoint(baked.bounds.center);
                    void CompareLarge(int w, int h, float depth, float dx, float dy) {
                        var active = RenderTexture.active;
                        var large = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                        var frame = new Texture2D(w, h, TextureFormat.RGBA32, false);
                        try {
                            camera.targetTexture = large;
                            camera.transform.position = center + camera.transform.right * dx + camera.transform.up * dy - camera.transform.forward * depth;
                            camera.ResetProjectionMatrix();
                            void Draw(bool local) {
                                batch.LocalComposite = local;
                                camera.Render();
                                RenderTexture.active = large;
                                frame.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                                Require(stage.Effect.LastDraws == 1 && batch.input.width == w && batch.input.height == h,
                                    "Invalid high-resolution target");
                            }
                            Portrait.RepeatVectors = Portrait.SubmittedVectors = 0;
                            Portrait.ForceVectorWrites = true;
                            try { Draw(false); }
                            finally { Portrait.ForceVectorWrites = false; }
                            int submitted = Portrait.SubmittedVectors;
                            var reference = frame.GetRawTextureData();
                            Portrait.RepeatVectors = Portrait.SubmittedVectors = 0;
                            Draw(true);
                            Require(submitted == Portrait.SubmittedVectors + Portrait.RepeatVectors,
                                "Vector submission accounting");
                            Debug.Log($"CB VECTOR PASS {p.id} {w}x{h} baseline={submitted} submitted={Portrait.SubmittedVectors} skipped={Portrait.RepeatVectors}");
                            var result = frame.GetRawTextureData<byte>();
                            Require(stage.Effect.ReadWork(camera, out _, out int pixels), "Missing high-resolution resolve");
                            var mode = stage.Effect.ResolveFor(camera);
                            int changedPixels = 0, lit = 0;
                            for (int i = 0; i < reference.Length; i += 4) {
                                if (reference[i] + 2 * reference[i+1] + reference[i+2] >= 384) ++lit;
                                if (reference[i] != result[i] || reference[i+1] != result[i+1] ||
                                    reference[i+2] != result[i+2] || reference[i+3] != result[i+3]) ++changedPixels;
                            }
                            Require(lit > 1000 && changedPixels == 0, $"high-resolution lit={lit} changed pixels={changedPixels}");
                            if (fallback == Portrait.ResolveMode.Shader)
                                Require(mode == fallback && pixels < w * h * .8f, "high-resolution crop path missed");
                            Debug.Log($"PORTRAIT RESOLVE PASS {p.id} {w}x{h} mode={mode} area={pixels}/{w*h} lit={lit} differences={changedPixels}");
                            if (mode == Portrait.ResolveMode.Shader && contract != "EF30")
                                MeasureResolve($"{p.id} {w}x{h}", resources.Contour, stage.Effect.PreviewCapture(camera), large,
                                    stage.Effect.InstancePaint(skin)[0], batch.input.Project(skin.bounds), contract == "PremulRGB");
                            if (p.id == "Daniya" || p.id == "Perlica") {
                                batch.Transient = true;
                                Draw(true);
                                Require(stage.Effect.Temporary(camera) && reference.SequenceEqual(frame.GetRawTextureData()),
                                    "Pooled high-resolution preview mismatch");
                                Debug.Log($"PORTRAIT POOL PASS {p.id} {w}x{h}");
                            }
                        } finally {
                            batch.Transient = false;
                            camera.targetTexture = target;
                            RenderTexture.active = active;
                            RenderTexture.ReleaseTemporary(large);
                            Object.DestroyImmediate(frame);
                        }
                    }
                    CompareLarge(3840, 2160, 3f, 1.39f, .76f);
                    CompareLarge(5420, 2464, 3.6f, -1.92f, -.75f);
                } finally {
                    batch.LocalComposite = true;
                    PortraitPlatform.Scissor = scissor;
                    skin.localBounds = originalBounds;
                    camera.orthographic = true;
                    camera.transform.position = position;
                    camera.ResetProjectionMatrix();
                }
                // Same loaded actor, different deferred UI cameras and sizes.
                // Measure the isolated attachment and the actual resolved image.
                foreach (var dims in new[] { (780,1500), (1248,1814), (780,1500) }) {
                    var other = new GameObject("RolePreview").AddComponent<Camera>();
                    var rt = RenderTexture.GetTemporary(dims.Item1, dims.Item2, 24, RenderTextureFormat.ARGB32);
                    var active = RenderTexture.active;
                    try {
                        other.CopyFrom(camera);
                        other.enabled = false;
                        other.targetTexture = rt;
                        other.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
                        Require(stage.Prepare(other), "Missing cross-camera pose " + p.id);
                        other.Render();
                        stage.After(other);
                        var raw = PreviewStage.Sample(stage.Effect.PreviewCapture(other));
                        var final = PreviewStage.Sample(rt);
                        Debug.Log($"PORTRAIT SWITCH {p.id} {rt.width}x{rt.height} coverage={raw.covered} lit={raw.lit} final={final.lit}");
                        Require(raw.covered > 40 && raw.lit > 20 && final.lit > 20 && RenderTexture.active == active,
                            "Missing cross-camera illumination or leaked render target " + p.id);
                    } finally {
                        stage.Effect.Detach(other);
                        RenderTexture.active = active;
                        other.targetTexture = null;
                        RenderTexture.ReleaseTemporary(rt);
                        Object.DestroyImmediate(other.gameObject);
                    }
                }
                // Older packs expose waveMix only. The 2.5 control must affect
                // the actual camera output with time, lighting and pose held fixed.
                var mix = p.art.role?.controls?.SingleOrDefault(c => c.id == "wave25Mix");
                if (mix != null) {
                    Require(mix.target == "vector" && mix.property == "_CB25Art" && mix.channel == "w",
                        "Wave 2.5 control points at the wrong material channel");
                    var paint = stage.Effect.InstancePaint(stage.Snapshots().Single().rig.Skin);
                    var slots = Enumerable.Range(0, paint.Length).Where(mix.Matches).ToArray();
                    var prior = slots.Select(i => paint[i].GetVector(mix.property).w).ToArray();
                    try {
                        Color32[] Sample(float value, string name) {
                            stage.Effect.SetControl(mix, value);
                            return Read(name);
                        }
                        int Difference(Color32[] a, Color32[] b) => a.Zip(b, (x,y) =>
                            Math.Abs(x.r-y.r) + Math.Abs(x.g-y.g) + Math.Abs(x.b-y.b)).Count(delta => delta > 6);
                        var low = Sample(mix.min, "Wave25Min");
                        var high = Sample(mix.max, "Wave25Max");
                        var reset = Sample(mix.min, null);
                        int pixels = Difference(low, high), drift = Difference(low, reset);
                        Debug.Log($"WORKSHOP WAVE25 {p.id} slots={slots.Length} changed={pixels} drift={drift}");
                        Require(pixels > 100 && drift <= pixels / 100, "Wave 2.5 mix did not change and restore the image");
                    } finally {
                        for (int i = 0; i < slots.Length; i++) mix.Apply(paint[slots[i]], prior[i]);
                    }
                }
                // A face card may have the exact same three pieces as the
                // active outfit. Its snapshot must never lose the host depth
                // to a second animated clone, including during layer changes.
                var card = new List<SkinnedMeshRenderer>();
                try {
                    foreach (var part in parts) {
                        var copy = Object.Instantiate(part, part.transform.parent, false);
                        card.Add(copy);
                        copy.forceRenderingOff = false;
                        copy.gameObject.layer = 23;
                        stage.Observe(copy);
                    }
                    stage.Tick(1f / 60);
                    camera.cullingMask = 1 << 23;
                    int draws = fittings.Last().begins;
                    var frame = Read("EquippedCard");
                    Require(fittings.Last().begins == draws, "Equipment leaked into another layer");
                    Require(stage.Actors == 1 && stage.Effect.LastHosts == 3 && stage.Effect.LastDraws == 3 &&
                        card.All(s => !s.forceRenderingOff) && parts.All(s => s.forceRenderingOff) &&
                        frame.Count(c => c.r + 2 * c.g + c.b >= 480) > 200, "Equipped card lost its own hosts");
                    camera.cullingMask = 1 << 22;
                    camera.Render();
                    Require(stage.Effect.LastHosts == 0 && stage.Effect.LastDraws == 1, "Card leaked into main view");
                } finally {
                    foreach (var copy in card) if (copy) Object.DestroyImmediate(copy.gameObject);
                }
                Require(stage.Prepare(camera) && fittings.Last().current == camera, "Missing camera pass");
                stage.Restore();
                Require(!fittings.Last().current, "Equipment left active after missed post-render");
                stage.After(camera);
                parts[1].enabled = false;
                stage.Tick(1f / 60);
                camera.Render();
                Require(stage.Actors == 0 && stage.Effect.LastHosts == 2 && parts.All(s => !s.forceRenderingOff), "Failed mixed outfit fallback");
                parts[1].enabled = true;
                Require(fittings.All(item => item.releases == 1 && !item.current),
                    "Mixed outfit retained equipment bindings");
                Debug.Log("WORKSHOP FIT PASS " + p.id);
                Require(errors.Count == 0, "Stage errors " + string.Join(",", errors));
                Debug.Log($"PREVIEW SURFACES PASS {p.id} firstFrame={changed} account=3 rig=1 mixed=2");
            } finally {
                Camera.onPreCull -= Before;
                Camera.onPostRender -= After;
            }
            stage.Dispose();
            Require(camera.commandBufferCount == 0, "Leaked preview buffers");
            var equipped = new HashSet<SkinnedMeshRenderer>(parts);
            using (var scene = new PreviewStage(p, pack, assets, assets.Avatar.sharedMaterials, shader, 0,
                new EyeSettings(), new GazeSettings(), s => equipped.Contains(s), null, Debug.Log, equipped.Contains)) {
                style.Apply(scene.Effect);
                Fitting localFit = null;
                scene.Fit = rig => localFit = new Fitting(rig);
                foreach (var part in parts) scene.Observe(part);
                scene.Tick(1f / 60);
                Require(scene.World && scene.Actors == 1 && !scene.Snapshots().Single().rig.Preview,
                    "World character incorrectly marked as preview");
                Require(scene.Prepare(camera), "World capture rejected: " + scene.Effect.Status);
                var livePixels = Read("WorldPortrait");
                scene.After(camera);
                Require(scene.Effect.LastDraws == 1 && scene.Effect.LastHosts == 0 &&
                    livePixels.Any(x => !x.Equals(livePixels[0])), "No isolated world character");
                var fullRect = camera.rect;
                var partialRect = new Rect(.17f,.08f,.52f,.79f);
                int buffers = camera.commandBufferCount;
                scene.Effect.Detach(camera);
                camera.rect = partialRect;
                var plain = Read(null);
                var group = new Portrait.Batch();
                for (int passIndex = 0; passIndex < 2; passIndex++) {
                    Require(scene.Prepare(camera, passIndex==0 ? group : null), "Partial world capture " + scene.Effect.Status);
                    var overlay = Read(null);
                    scene.After(camera);
                    var area = camera.pixelRect;
                    int changed = 0, outside = 0;
                    for (int i = 0; i < overlay.Length; i++) {
                        if (overlay[i].Equals(plain[i])) continue;
                        int x = i % target.width, y = i / target.width;
                        if (x < Mathf.FloorToInt(area.xMin) || x >= Mathf.CeilToInt(area.xMax) ||
                            y < Mathf.FloorToInt(area.yMin) || y >= Mathf.CeilToInt(area.yMax)) ++outside;
                        else ++changed;
                    }
                    Require(changed>100 && outside==0 && camera.rect==partialRect && camera.commandBufferCount==buffers,
                        $"Misplaced scene viewport changed={changed} outside={outside}");
                    Debug.Log($"WORLD LAYOUT PASS {p.id} mode={(passIndex==0 ? "group" : "single")} changed={changed} outside={outside}");
                }
                // A texture-backed sub-view cannot exercise RenderStack's
                // smaller, viewport-local depth. Allocate the actual player
                // capture with no texture and inspect its size on this frame.
                scene.Effect.Detach(camera);
                camera.targetTexture = null;
                camera.orthographic = false;
                camera.allowHDR = true;
                var savedActive = RenderTexture.active;
                try {
                    RenderTexture.active = null;
                    group.LocalComposite = false;
                    foreach (float scale in new[] { 2f/3, .5f, 1f, 2f/3 }) {
                        camera.rect = new Rect(0,0,scale,scale);
                        group.Reset();
                        Require(scene.Prepare(camera, group), "RenderStack prepare " + scene.Effect.Status);
                        int expected = camera.scaledPixelWidth * camera.scaledPixelHeight;
                        Require(expected > 0 && scene.Effect.ReadWork(camera, out long bytes, out int pixels) &&
                            (pixels == expected || pixels == 2 * expected) && bytes == 4L * pixels &&
                            camera.commandBufferCount == buffers, "Incorrect RenderStack allocation at " + scale);
                        camera.Render();
                        scene.After(camera);
                    }
                    Debug.Log("WORLD SCREEN PASS " + p.id);
                } finally {
                    scene.Effect.Detach(camera);
                    RenderTexture.active = savedActive;
                    camera.orthographic = true;
                    camera.allowHDR = false;
                    camera.targetTexture = target;
                    camera.rect = fullRect;
                }
                SpeechChecks(p, scene.Snapshots().Single().rig.Skin);
                SceneChecks(p, scene, camera);
                // Native Skin.Apply after Tick, before the next world camera.
                // Keep the old transforms alive to expose stale references.
                var prior = scene.Snapshots().Single().rig;
                var slot = parts.First(s => s.bones.Any(t => t && t.name == "Base HumanRPalm"));
                var savedBones = slot.bones;
                var wrist = savedBones.First(t => t && t.name == "Base HumanRPalm");
                scene.LateWorldPose = s => true;
                scene.PrimaryView = c => false;
                int samples = localFit.poses;
                var oldWrist = wrist.localRotation;
                var displayWrist = prior.Skin.bones.First(t=>t && t.name==p.joints.First(j=>j.driver==wrist.name).source);
                var oldDisplay = displayWrist.rotation;
                scene.Restore();scene.Tick(1f/60);
                Require(localFit.poses==samples,"World pose ran before native IK");
                wrist.localRotation *= Quaternion.Euler(0,25,0);
                scene.Collect(camera);
                Require(localFit.poses==samples,"Optic stole the world pose");
                scene.PrimaryView = c => c==camera;
                scene.Collect(camera);scene.Collect(camera);
                Require(localFit.poses==samples+1 && Quaternion.Angle(oldDisplay,displayWrist.rotation)>10,"Late world IK not sampled exactly once");
                wrist.localRotation=oldWrist;
                scene.LateWorldPose=null;scene.PrimaryView=null;
                scene.Restore();scene.Tick(1f/60);
                Require(localFit.poses==samples+2,"First-person timing not restored");
                Debug.Log($"WORLD LATE IK PASS {p.id} optic=ignored pose=once return=normal");
                var substitute = UnityEngine.Object.Instantiate(wrist.gameObject, wrist.parent);
                substitute.name = wrist.name;
                try {
                    scene.Restore();
                    scene.Tick(1f / 60);
                    slot.bones = savedBones.Select(t => t == wrist ? substitute.transform : t).ToArray();
                    scene.Observe(slot, true);
                    Require(scene.Collect(camera), "Late world rebind lost camera");
                    var currentRig = scene.Snapshots().Single().rig;
                    Require(currentRig != prior && !prior.Model && currentRig.Showing, "Late world rebind retained stale hand");
                    scene.Restore();
                    slot.bones = savedBones;
                    scene.Observe(slot, true);
                    scene.Tick(1f / 60);
                    Require(!currentRig.Model && scene.Snapshots().Single().rig.Showing, "Lost world hand on restore");
                    Debug.Log("WORLD REBIND PASS " + p.id);
                } finally {
                    slot.bones = savedBones;
                    UnityEngine.Object.DestroyImmediate(substitute);
                }
                var firstRig = scene.Snapshots().Single().rig;
                scene.CanResize = (rig, size) => false;
                scene.Resize(1.15f);
                scene.Tick(1f / 60);
                Require(scene.Actors == 1 && scene.Snapshots().Single().rig == firstRig, "Blocked resize dropped original rig");
                scene.CanResize = null;
                // POV and distance changes must not destroy the rig during temporary hiding.
                foreach (var part in parts) part.enabled = false;
                scene.Restore();
                scene.Tick(1f / 60);
                Require(!firstRig.Showing && parts.All(s => !s.forceRenderingOff), "Hidden POV leaked override");
                var lower = parts.Single(x => x.sharedMesh.name == p.id + "_bottom");
                var sourceLower = lower.sharedMesh;
                lower.enabled = true;
                scene.LocalFirstPerson = s => true;
                scene.Tick(1f / 60);
                Require(!firstRig.Showing && !lower.forceRenderingOff && lower.sharedMesh &&
                    lower.sharedMesh.vertexCount == sourceLower.vertexCount, "Lost first-person lower renderer");
                var displayMesh = firstRig.Skin.sharedMesh;
                var probe = UnityEngine.Object.Instantiate(sourceLower);
                try {
                    bool exact = PartRest.Recover(probe, displayMesh, false);
                    var sourceUv = sourceLower.uv;
                    var fullUv = displayMesh.uv;
                    int j = 0, matched = 0;
                    foreach (var uv in sourceUv) {
                        while (j < fullUv.Length && !fullUv[j].Equals(uv)) ++j;
                        if (j == fullUv.Length) break;
                        ++j;
                        ++matched;
                    }
                    Require(!exact || lower.sharedMesh != sourceLower, "Exact lower body mesh was not used");
                    Debug.Log($"LOWER POV {p.id} mapped={lower.sharedMesh != sourceLower} topology={exact} orderedUV={matched}/{sourceUv.Length}");
                } finally { UnityEngine.Object.DestroyImmediate(probe); }
                scene.LocalFirstPerson = s => false;
                foreach (var part in parts) part.enabled = true;
                scene.Restore();
                scene.Tick(1f / 60);
                Require(scene.Actors == 1 && scene.Snapshots().Single().rig == firstRig && firstRig.Showing, "Lost body on POV restore");
                Require(lower.sharedMesh == sourceLower, "Unreleased first-person lower mesh");
                equipped.Remove(head);
                scene.Restore();
                scene.Tick(1f / 60);
                Require(scene.Actors == 0 && parts.All(s => !s.forceRenderingOff), "Unequip retained scene owner");
                equipped.Add(head);
                scene.Observe(head, true);
                scene.Tick(1f / 60);
                Require(scene.Actors == 1, "Failed to re-equip");
                equipped.Clear();
                scene.Restore();
                scene.Tick(1f / 60);
                Require(scene.Actors == 0 && scene.Hosts == 0 && parts.All(s => !s.forceRenderingOff),
                    "Released player retained a renderer");
            }
            Require(camera.commandBufferCount == 0, "Leaked world buffers");
            Debug.Log($"PLAYER LIFECYCLE PASS {p.id} draw/hide/return/change/release");
            for (int i = 0; i < parts.Count; ++i)
                Require(parts[i].sharedMaterials.SequenceEqual(materials[i]), "Changed host materials");
        } finally {
            for (int i = 0; i < parts.Count; ++i) {
                parts[i].gameObject.layer = oldLayers[i];
                parts[i].localBounds = oldBounds[i];
            }
            RenderTexture.active = original;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(baked);
        }
    }
}
