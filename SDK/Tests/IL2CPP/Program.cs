using System.Reflection;
using SPTushonka.Reflection.Patching;
using System.Runtime.Loader;
using System.Diagnostics;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Unity.IL2CPP;
using CharacterBridge;
using CharacterBridge.Diagnostics;
using CharacterBridge.Tests;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Key = CharacterBridge.PreviewWeapons.Key;
using Mount = CharacterBridge.PreviewWeapons.Mount;
using Match = CharacterBridge.PreviewWeapons.Match;

// Use the target loader's real discovery and configuration code. Never write under GameDir.
string root = Path.GetFullPath(args[0]);
string[] dirs = ["core", "plugins/sptushonka", "interop"];
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (var dir in dirs)
    {
        var path = Path.Combine(root, "BepInEx", dir, name.Name + ".dll");
        if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
    }
    return null;
};
if (args.Length == 3 && args[1] == "--dance")
{
    DanceTests.Run(Path.Combine(root, "BepInEx", "core"), Path.GetFullPath(args[2]));
    return;
}
if (args.Length == 2 && args[1] == "--local-roles")
{
    LocalRoles.Run();
    return;
}
if (args.Length >= 3 && args[1] == "--profile")
{
    foreach (var file in args.Skip(2)) RigMetadataTests.Source(file);
    Console.WriteLine($"PASS {args.Length - 2} authoring profiles");
    return;
}
if (args.Length >= 3 && args[1] == "--rig")
{
    foreach (var workspace in args.Skip(2)) RigMetadataTests.Export(Path.GetFullPath(workspace));
    return;
}
string fixture = args.Length == 2 ? Path.GetFullPath(args[1]) : null;
Tests.Run(Path.Combine(root, "BepInEx", "core"), fixture);
if (fixture != null) DiscoveryTests.Run(fixture);

static class Tests
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
    }

    static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    // Keep on-stack replacement of the benchmark loop out of the 0-byte assertion.
    // The production MenuGate itself runs with the default JIT settings.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private static bool ObserveMenu(MenuGate menu, int start)
    {
        bool stable = true;
        for (int frame = 0; frame < 10000; frame++)
            stable &= menu.Observe(start + frame, true) == MenuGate.State.Running;
        return stable;
    }

    internal static void Run(string core, string fixture)
    {
        var menu = new MenuGate(100);
        Check(menu.SearchDue(100) && !menu.SearchDue(1099) && menu.SearchDue(1100), "menu scan throttle");
        Check(menu.Observe(1100, false) == MenuGate.State.Waiting &&
              menu.Observe(1200, true) == MenuGate.State.Waiting &&
              menu.Observe(1699, true) == MenuGate.State.Waiting &&
              menu.Observe(1700, true) == MenuGate.State.Running, "stable menu entry");
        Check(menu.Observe(1800, false) == MenuGate.State.Waiting &&
              menu.Observe(2100, true) == MenuGate.State.Waiting &&
              menu.Observe(2200, false) == MenuGate.State.Waiting &&
              menu.Observe(3000, true) == MenuGate.State.Waiting &&
              menu.Observe(3500, true) == MenuGate.State.Running, "menu loss and recovery");
        Check(ObserveMenu(menu, 3501), "menu warmup");
        long initialBytes = GC.GetAllocatedBytesForCurrentThread();
        bool stable = ObserveMenu(menu, 13501);
        long menuBytes = GC.GetAllocatedBytesForCurrentThread() - initialBytes;
        Check(stable, "menu stability");
        Check(menuBytes == 0, $"menu gate allocated {menuBytes} bytes");
        Check(menu.Observe(300100, true) == MenuGate.State.TimedOut &&
              new MenuGate(100).Observe(300100, false) == MenuGate.State.TimedOut, "menu deadline");
        Console.WriteLine("PASS menu entry, pause, resume, timeout, 10000 steady observations 0 B");
        var dir = Directory.CreateTempSubdirectory("cb-p1-");
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        typeof(BepInEx.Paths).GetProperty("GameRootPath", flags).SetValue(null, fixture ?? dir.FullName);
        typeof(BepInEx.Paths).GetProperty("ConfigPath", flags).SetValue(null, dir.FullName);
        typeof(BepInEx.Paths).GetProperty("BepInExConfigPath", flags).SetValue(null, Path.Combine(dir.FullName, "BepInEx.cfg"));
        Discover(core);
        WorkshopParity.Migration(dir.FullName);
        CheckJournal(dir.FullName);
        CheckBatch();
        OverviewTests.Run();
        PortraitPassTests.Run();
        IntegrationTests.Run();
        HandSettings();
        KnuckleCost();
        RigMetadataTests.Run();
        Lifecycle(dir.FullName);
        Timing();
        Console.WriteLine("PASS managed loader, config, lifecycle, allocations and timing");
    }

    static void CheckBatch()
    {
        var released = new List<string>();
        var errors = new List<string>();
        var passed = new List<string>();
        IEnumerable<int> Exercise(string id)
        {
            try
            {
                yield return 1;
                if (id == "bad") throw new InvalidOperationException("renderer");
                yield return 2;
            }
            finally { released.Add(id); }
        }
        var result = ProbeBatch.Run(["bad", "good"], "body", Exercise, passed.Add, errors.Add).ToArray();
        Check(released.SequenceEqual(["bad", "good"]) && result.Contains(2) && errors.Count == 2 &&
              errors[0].Contains("renderer") && passed.Count == 0, "pilot failure isolation");
        released.Clear();
        ProbeBatch.Run(["a", "b"], "body", Exercise, passed.Add, errors.Add).Take(1).ToArray();
        Check(released.SequenceEqual(["a"]) && passed.Count == 0, "cancelled pilot cleanup");
        ProbeBatch.Run(["a", "b"], "body", Exercise, passed.Add, errors.Add).ToArray();
        Check(passed.SequenceEqual(["P4 PASS body"]), "both pilots required");
        Console.WriteLine("PASS independent pilot failures, cancellation and aggregate result");
    }

    static void CheckJournal(string root)
    {
        string path = Path.Combine(root, "started");
        var id = Guid.NewGuid();
        using (var journal = new ProbeJournal(path, id))
        {
            journal.Write("P4 opening daniya");
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            Check(reader.ReadLine()?.EndsWith(id.ToString()) == true &&
                  reader.ReadLine()?.EndsWith("P4 opening daniya") == true && reader.EndOfStream,
                "probe progress before shutdown");
            journal.Write("P4 FAIL interrupted\r\nP4 PASS spoof");
        }
        var saved = File.ReadAllLines(path);
        Check(saved.Length == 3 && saved[2].Contains("P4 FAIL interrupted | P4 PASS spoof"),
            "multiline diagnostic");
        Reject<IOException>(() => new ProbeJournal(path, Guid.NewGuid()).Dispose());
        Check(File.ReadAllLines(path).SequenceEqual(saved), "restart overwrote evidence");
        File.Delete(path);
        Console.WriteLine("PASS single-use probe evidence, flush and restart");
    }

    // Exercise a display-sized buffer in the actual net10.0 build without a
    // running player. Do not time loader startup, warmup or report formatting.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    static void KnuckleCost()
    {
        const int frames = 600, count = 1002;
        var buffer = new UnityEngine.Vector3[count];
        var axis = default(UnityEngine.Vector3);
        var offset = default(UnityEngine.Vector3);
        axis.z = 1;
        offset.x = .005f;
        offset.y = .003f;
        long start = 0, allocated = 0;
        int writes = 0;
        for (int frame = -120; frame < frames; ++frame)
        {
            if (frame == 0)
            {
                writes = 0;
                allocated = GC.GetAllocatedBytesForCurrentThread();
                start = Stopwatch.GetTimestamp();
            }
            float bend = (frame & 1) == 0 ? .8f : .2f;
            for (int i = 0; i < count; ++i)
                if (MotionMath.Knuckle(ref buffer[i], default, offset, axis, bend, .5f + .0004f * i, .006f))
                    ++writes;
        }
        long ticks = Stopwatch.GetTimestamp() - start;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(writes == count * frames && allocated == 0, "hand kernel output or allocation");
        Console.WriteLine(FormattableString.Invariant(
            $"PASS managed knuckles vertices={count} iterations={frames} writes={writes} bytes={allocated} meanUs={ticks * 1e6 / Stopwatch.Frequency / frames:F3}"));
    }

    static void HandSettings()
    {
        const string legacy = """{"version":2,"role":"Pilot","changes":[{"key":"depth","value":-4.5},{"key":"fp","value":0.25}]}""";
        var values = new HandValues();
        values.Decode(legacy, "Pilot");
        Check(values["depth"] == -4.5f && values["fp"] == .25f && values["palm"] == 1, "legacy hand settings");
        var revision = values.Revision;
        var encoded = values.Encode("Pilot");
        values.Decode(encoded, "Pilot");
        Check(values.Revision == revision && revision == 2, "idempotent hand settings");
        Reject<InvalidDataException>(() => values.Decode(legacy, "Other"));
        Reject<InvalidDataException>(() => values.Decode(legacy.Replace("fp", "depth"), "Pilot"));
        Reject<InvalidDataException>(() => values.Decode(legacy.Replace("fp", "bad"), "Pilot"));
        Reject<System.Text.Json.JsonException>(() => values.Decode(legacy + "{}", "Pilot"));
        Reject<System.Text.Json.JsonException>(() => values.Decode(legacy.Replace("\"fp\"", "\"fp\",\"key\":\"bad\""), "Pilot"));
        Check(values.Encode("Pilot") == encoded && values.Revision == revision, "atomic hand settings rejection");
        values.Decode(legacy.Replace("-4.5", "-999"), "Pilot");
        Check(values["depth"] == -12, "clamped depth");
        values.Decode("""{"version":2,"role":"Pilot","changes":[]}""", "Pilot");
        Check(HandValues.Schema.All(field => values[field.key] == field.initial), "restore defaults");
    }

    static void Discover(string core)
    {
        using var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(core);
        var path = typeof(BridgePlugin).Assembly.Location;
        using var dll = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver });
        var solver = dll.MainModule.GetType("CharacterBridge.Soft.EZSoftBone");
        Check(solver?.BaseType?.FullName == "System.Object" &&
              dll.MainModule.GetType("CharacterBridge.Presentation") != null &&
              dll.MainModule.GetType("CharacterBridge.Soft.EZSoftBoneMaterial") == null,
              "managed overview presentation boundary");
        var plugins = dll.MainModule.Types
            .Where(t => t.BaseType?.FullName == typeof(BasePlugin).FullName)
            .Select(t => BaseChainloader<BasePlugin>.ToPluginInfo(t, path)).ToArray();
        Check(plugins.Length == 2 && plugins.All(p => p != null), "BepInEx discovery");
        var main = plugins.Single(p => p.Metadata.GUID == BridgePlugin.Id);
        Check(main.Metadata.Version.ToString() == BridgeRelease.Version, "plugin version");
        Check(main.Dependencies.Single().DependencyGUID == "com.sptushonka.custom", "5.0 dependency");
        Check(plugins.Single(p => p.Metadata.GUID == "volcano.characterbridge")
            .Dependencies.Single().DependencyGUID == BridgePlugin.Id, "legacy marker");
        Check(main.Processes.Single().ProcessName == "EscapeFromTarkov.exe", "process filter");
        var driver = dll.MainModule.GetType("CharacterBridge.BridgeDriver");
        CheckNativeBuffers(dll.MainModule);
        var math = dll.MainModule.GetType("CharacterBridge.MotionMath");
        foreach (var method in math.Methods)
        foreach (var instruction in method.Body.Instructions)
        {
            if (instruction.Operand is not MethodReference call) continue;
            Check(call.DeclaringType == math || call.DeclaringType.FullName is "System.Math" or "System.MathF",
                "interop or unexpected call in motion math: " + call.Name);
        }
        Console.WriteLine("PASS motion math without Unity or IL2CPP calls");
        var area = dll.MainModule.GetType("CharacterBridge.ResolveArea");
        foreach (var method in area.Methods.Where(m => m.Name != "Insets" && m.Name != "get_Scissor"))
        foreach (var call in method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>())
            Check(call.DeclaringType == area || call.DeclaringType.FullName is "System.Math" or "System.MathF",
                "unexpected interop in projected bounds: " + call.FullName);
        Console.WriteLine("PASS resolve projection without Unity or IL2CPP calls");
        var pmx = dll.MainModule.GetType("CharacterBridge.PmxMaterialMath");
        foreach (var method in pmx.Methods)
        foreach (var call in method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>())
            Check(call.DeclaringType == pmx || call.DeclaringType.FullName == "System.Single",
                "unexpected interop in PMX material math: " + call.FullName);
        Console.WriteLine("PASS PMX material math without Unity or IL2CPP calls");
        var binding = dll.MainModule.GetType("CharacterBridge.FirstPersonHands").NestedTypes.Single(t => t.Name == "Binding");
        var pose = binding.Methods.Single(m => m.Name == "Pose");
        var sample = binding.Methods.Single(m => m.Name == "Changed");
        var reads = sample.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Where(m => m.DeclaringType.FullName == "UnityEngine.Transform").Select(m => m.Name).ToArray();
        Check(reads.Count(m => m == "GetPositionAndRotation") == 1 &&
              reads.Count(m => m == "get_position") == 1 && reads.Count(m => m == "get_rotation") == 1,
              "hand capture must preserve both paired and fallback transform reads");
        Check(!pose.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m =>
              m.DeclaringType.FullName == "UnityEngine.Transform" &&
              m.Name is "get_position" or "get_rotation" or "GetPositionAndRotation"),
              "pose must consume the captured transform sample");
        Console.WriteLine("PASS hand capture and fallback without a second pose read");
        var setter = pose.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Single(m => m.Name == "set_bindposes");
        Check(binding.Fields.Single(f => f.Name == "matrices").FieldType.FullName == setter.Parameters.Single().ParameterType.FullName,
            "bind pose buffer must match the native setter without per-pose array conversion");
        Check(driver.BaseType.FullName == "UnityEngine.MonoBehaviour" &&
            driver.Methods.Any(m => m.IsConstructor && m.IsPublic && m.Parameters.Count == 1 &&
                m.Parameters[0].ParameterType.FullName == "System.IntPtr"), "native driver constructor");
        foreach (var callback in new[] { "LateUpdate", "OnDisable", "OnDestroy" })
            Check(driver.Methods.Any(m => m.Name == callback && !m.IsStatic && !m.HasParameters &&
                m.ReturnType.FullName == "System.Void"), callback);
        Console.WriteLine($"BepInEx discovered {main.Metadata.GUID} {main.Metadata.Version} + legacy marker");
    }

    static void CheckNativeBuffers(ModuleDefinition module)
    {
        // An implicit copy just before a write-back call loses its result. For mesh
        // setters the same copy can allocate a full native array on every frame.
        var expected = new HashSet<string>
        {
            "Binding.GetBlendShapeFrameVertices", "LidMap.GetBlendShapeFrameVertices", "Cuff.AddBlendShapeFrame",
            "ActionGrounding.RaycastNonAlloc", "View.SetVectorArray", "PmxPlayer.set_uv",
            "Binding.set_bindposes", "Binding.set_vertices", "LowerPose.set_bindposes", "ArmSkin.set_vertices",
            "PlaneBuffer.CalculateFrustumPlanes", "PlaneBuffer.TestPlanesAABB",
            "LightSet.SetGlobalVectorArray", "EF30Frame.SetGlobalVectorArray"
        };
        var seen = new HashSet<string>();
        foreach (var type in module.GetTypes())
        foreach (var method in type.Methods.Where(m => m.HasBody))
        foreach (var call in method.Body.Instructions)
        {
            if (call.Operand is not MethodReference target) continue;
            Check(target.DeclaringType.FullName != "UnityEngine.AssetBundle" || target.Name != "Contains",
                "unreliable optional bundle lookup in " + method.FullName);
            Check(!(target.DeclaringType.FullName == "UnityEngine.Shader" && target.Name == "GetPropertyType") &&
                  !(target.DeclaringType.FullName == "UnityEngine.Material" && target.Name == "HasVector"),
                "unsupported shader introspection in " + method.FullName);
            var key = type.Name + "." + target.Name;
            if (type.Name == "PlaneBuffer" && target.DeclaringType.FullName == "UnityEngine.GeometryUtility")
                Check(target.Parameters.Any(p => p.ParameterType.FullName.Contains("Il2CppStructArray`1<UnityEngine.Plane>")),
                    "missing native frustum buffer at " + key);
            // The target Unity 6 getter calls AsSpan even on omitted channels.
            // Check all reads, including any new ones outside the original two callers.
            bool frame = target.DeclaringType.FullName == "UnityEngine.Mesh" &&
                         (target.Name == "GetBlendShapeFrameVertices" || key == "Cuff.AddBlendShapeFrame");
            if (!expected.Contains(key) && !frame) continue;
            seen.Add(key);
            var prev = call.Previous;
            if (frame)
            {
                Check(prev?.OpCode == OpCodes.Ldsfld && prev.Previous?.OpCode == OpCodes.Ldsfld &&
                      prev.Operand is FieldReference empty && empty.Name == "Empty" &&
                      empty.DeclaringType.FullName == "CharacterBridge.BlendShapeBuffers" &&
                      prev.Previous.Operand is FieldReference other && other.FullName == empty.FullName,
                    "unsafe optional blend shape buffers at " + key);
                prev = prev.Previous.Previous;
                Check(prev != null && prev.OpCode != OpCodes.Ldnull, "missing vertex buffer at " + key);
            }
            // RaycastNonAlloc also supplies scalar arguments after its output buffer.
            int window = target.Name == "RaycastNonAlloc" ? 8 : 1;
            for (int n = 0; n < window && prev != null; n++, prev = prev.Previous)
                if (prev.Operand is MethodReference conversion && conversion.Name == "op_Implicit" &&
                    conversion.Parameters[0].ParameterType.IsArray)
                    throw new Exception("Implicit array copy at " + key);
        }
        Check(expected.IsSubsetOf(seen), "missing array checks " + string.Join(", ", expected.Except(seen)));
        var buffers = module.GetType("CharacterBridge.BlendShapeBuffers");
        var init = buffers.Methods.Single(m => m.Name == ".cctor");
        var store = init.Body.Instructions.Single(i => i.OpCode == OpCodes.Stsfld &&
            i.Operand is FieldReference field && field.Name == "Empty");
        Check(store.Previous.OpCode == OpCodes.Newobj && store.Previous.Previous.OpCode == OpCodes.Ldc_I4_0,
            "omitted shape channels require an empty native array");
        Console.WriteLine("PASS native output and reusable mesh buffers");
    }

    static void Lifecycle(string dir)
    {
        PatchChecks();
        WorkshopChecks();
        var views = new ExternalViewAdapters();
        void VerifyViews(bool optional)
        {
            Check(PlayerRoster.ExternalView(EFT.EPointOfView.FreeCamera, views) == optional &&
                  PlayerRoster.ExternalView(EFT.EPointOfView.ThirdPerson, views) &&
                  !PlayerRoster.ExternalView(EFT.EPointOfView.FirstPerson, views) &&
                  !PlayerRoster.ExternalView((EFT.EPointOfView)127, views), "local equipment view routing");
        }
        VerifyViews(false);
        views.Bind("other", "1.4.9"); VerifyViews(false);
        views.Bind("com.terkoiz.freecam", "1.4.9"); VerifyViews(true);
        views.Reset(); VerifyViews(false);
        views.Bind("com.terkoiz.freecam", "1.5.0"); VerifyViews(false);
        Check(!typeof(PlayerRoster).Assembly.GetReferencedAssemblies().Any(a => a.Name == "Terkoiz.Freecam"),
            "optional view must not require Freecam");
        Console.WriteLine("PASS native equipment and isolated optional view absent, active, reset and unsupported");
        Check(PreviewIconKey.Role("volcano_perlica/head.bundle") == "characterbridge/perlica.bundle" &&
            PreviewIconKey.Role("volcano_daniya/head.bundle") == "characterbridge/daniya.bundle", "head keys");
        foreach (var otherPath in new[] { null, "", "vanilla/head.bundle", "volcano_/head.bundle",
            "volcano_../head.bundle", "volcano_Daniya/head.bundle", "volcano_perlica/top.bundle",
            "volcano_a/b/head.bundle", "volcano_perlica/head.bundle.bak" })
            Check(PreviewIconKey.Role(otherPath) == null, "unexpected icon owner " + otherPath);
        foreach (int original in new[] { -1299055116, 2070024302, int.MinValue, 0, int.MaxValue })
        {
            int key = PreviewIconKey.Version(original, 123);
            Check(key != original && key == PreviewIconKey.Version(original, 123) &&
                key != PreviewIconKey.Version(original, 321) && key != PreviewIconKey.Version(~original, 123)
                && PreviewIconKey.Version(original, 0x43425002) != original
                && key != (original ^ 0x43425001 ^ 123), "portrait cache revision");
        }
        var blob = new byte[] { 7, 6, 5, 4 };
        var path = PortraitResources.BundleCache(dir, blob);
        Check(PortraitResources.BundleCache(dir, blob) == path, "Core bundle cache reuse");
        File.WriteAllBytes(path, new byte[blob.Length]);
        Reject<InvalidDataException>(() => PortraitResources.BundleCache(dir, blob));
        Check(File.ReadAllBytes(path).All(b => b == 0), "overwrote foreign Core bundle");
        File.Delete(path);
        Directory.Delete(Path.Combine(dir, "CharacterBridge"));
        var settings = new BepInEx.Configuration.ConfigFile(Path.Combine(dir,"render.cfg"), false);
        settings.SaveOnConfigSet = false;
        var exposure = settings.Bind("预览摄影棚","预览曝光",1.19f);
        exposure.Value = 1.31f;
        using (var rendering = new PortraitConfiguration(settings))
        {
            using (var workshop = new WorkshopRuntime(settings, _ => { }) { Rendering = rendering })
            {
                WorkshopParity.Check(settings);
                WorkshopParity.CheckEyes(settings);
                Check(!workshop.ObserveFrames && workshop.UseLocal == rendering.Local &&
                      workshop.UsePortrait2 == rendering.Shared, "dormant diagnostics");
            }
            Check(rendering.Refresh() && rendering.Style.rig.studioGain == 1.31f &&
                rendering.Style.shadows == .31f && rendering.Style.distance && rendering.Style.lighting, "legacy lighting defaults");
            var hold = new SpeechHold();
            Check(!hold.Update(true, false, true) && hold.Update(true, true, true) && hold.Update(true, false, true) &&
                !hold.Update(false, false, true) && !hold.Update(true, false, true) && hold.Update(true, true, true) &&
                !hold.Update(true, false, false), "Offline speech focus and release");
            Check(rendering.Speech.Offline.MainKey == UnityEngine.KeyCode.None && rendering.Speech.Phrases &&
                rendering.Speech.Voip && rendering.Speech.Strength == .8f && rendering.Speech.Gain == 1, "speech defaults");
            var phrases = settings.Bind("语音口型", "角色台词", true);
            var voip = settings.Bind("语音口型", "游戏语音", true);
            var lip = settings.Bind("语音口型", "口型幅度", .8f);
            var sensitivity = settings.Bind("语音口型", "声音灵敏度", 1f);
            phrases.Value = false; lip.Value = 0; sensitivity.Value = 4;
            Check(rendering.Refresh() && !rendering.Speech.Phrases && rendering.Speech.Voip &&
                rendering.Speech.Strength == 0 && rendering.Speech.Gain == 4, "speech mute and gain");
            phrases.Value = true; voip.Value = false; lip.Value = 1; sensitivity.Value = .25f;
            Check(rendering.Refresh() && rendering.Speech.Phrases && !rendering.Speech.Voip &&
                rendering.Speech.Strength == 1 && rendering.Speech.Gain == .25f, "speech input isolation");
            Console.WriteLine("PASS speech focus, release, input isolation and gain");
            var sensor = settings.Bind("环境光照", "跟随夜视与热成像", true);
            var rainWind = settings.Bind("渲染", "雨滴随风偏转", true);
            var rainMotion = settings.Bind("渲染", "雨滴随移动偏转", true);
            Check(rendering.FollowSensors && rendering.RainWind && rendering.RainMovement, "weather defaults");
            for (int flags = 0; flags < 8; ++flags)
            {
                sensor.Value = (flags & 1) != 0;
                rainWind.Value = (flags & 2) != 0;
                rainMotion.Value = (flags & 4) != 0;
                Check(rendering.Refresh() && rendering.FollowSensors == sensor.Value &&
                    rendering.RainWind == rainWind.Value && rendering.RainMovement == rainMotion.Value, "weather setting " + flags);
                Check(SceneWeather.Mode(rendering.FollowSensors, true, true) ==
                    (sensor.Value ? Portrait.Vision.Thermal : Portrait.Vision.Visible) &&
                    SceneWeather.Mode(rendering.FollowSensors, false, true) ==
                    (sensor.Value ? Portrait.Vision.Night : Portrait.Vision.Visible) &&
                    SceneWeather.Mode(rendering.FollowSensors, false, false) == Portrait.Vision.Visible, "sensor priority");
            }
            Console.WriteLine("PASS weather switches and sensor priority");
            Check(rendering.Body == "纯外观" && rendering.TerrainFeet && rendering.ArmStrength == 1, "body defaults");
            var mode = settings.Bind("身体适配","模式","纯外观");
            var strength = settings.Bind("动作","第一人称手臂放大",1f);
            var ground = settings.Bind("动作","双脚地形适配",true);
            foreach (var choice in new[] { "视角跟随", "完整身体", "纯外观" })
            {
                mode.Value = choice;
                strength.Value = choice == "完整身体" ? 0 : ArmSize.MaxStrength;
                ground.Value = !ground.Value;
                Check(rendering.Refresh() && rendering.Body == choice && rendering.TerrainFeet == ground.Value &&
                    rendering.ArmStrength == strength.Value, "body settings " + choice);
            }
            exposure.Value = .85f;
            Check(rendering.Style.rig.studioGain == 1.31f && rendering.Refresh() &&
                rendering.Style.rig.studioGain == .85f, "deferred lighting change");
            settings.Bind("渲染","角色自阴影",.31f).Value = .52f;
            Check(rendering.Refresh() && rendering.Style.shadows == .52f, "shadow refresh");
            settings.Bind("动作", "身体惯性", 1f).Value = .4f;
            settings.Bind("动作", "发丝迎风", 1f).Value = .6f;
            settings.Bind("优化", "角色碰撞精度", "高").Value = "自动";
            Check(rendering.Refresh() && rendering.AdaptiveContacts && rendering.Contacts==MotionContacts.Quality.High, "adaptive coverage");
            settings.Bind("优化", "角色碰撞精度", "高").Value = "极高";
            settings.Bind("优化", "Portrait 2.0", true).Value = false;
            settings.Bind("优化", "局部合成", true).Value = false;
            settings.Bind("渲染", "平滑眼镜镜片", true).Value = false;
            Check(rendering.Refresh() && rendering.BodyGain == .4f && rendering.HairDrag == .6f &&
                !rendering.AdaptiveContacts && rendering.Contacts == MotionContacts.Quality.Ultra && !rendering.Shared &&
                !rendering.Local && !rendering.SmoothLenses, "workshop motion and render controls");
            Check(rendering.Gaze.enabled && rendering.Gaze.idle && !rendering.Gaze.all &&
                  rendering.Gaze.limit == 48 && rendering.Gaze.threshold == 15, "legacy gaze defaults");
            settings.Bind("动作视线","启用镜头注视",true).Value = false;
            settings.Bind("动作视线","最大转头角度（度）",48f).Value = 92;
            Check(rendering.Gaze.enabled && rendering.Refresh() && !rendering.Gaze.enabled &&
                  rendering.Gaze.limit == 75, "deferred gaze and rotation bounds");
            Check(PortraitConfiguration.ColorValue("#102030") == 0x102030ff &&
                  PortraitConfiguration.ColorValue("10ff22aa") == 0x10ff22aa &&
                  !PortraitConfiguration.ColorValue("broken").HasValue, "legacy ink color");
            // All previous calls consumed a change. Warm the unchanged path
            // and the measuring loop before counting steady-state allocations.
            CheckSteadyStyle(rendering, 1024);
            long baseline = GC.GetAllocatedBytesForCurrentThread();
            CheckSteadyStyle(rendering, 10000);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - baseline;
            Check(allocated == 0, $"steady style allocations: {allocated} B");
            rendering.Dispose();
            exposure.Value = 1;
            Check(!rendering.Refresh(), "detached configuration");
        }
        Console.WriteLine("PASS Core bundle cache, lighting and contour migration, 10000 steady refreshes 0 B");
        string old = Path.Combine(dir, "volcano.characterbridge.cfg");
        string current = Path.Combine(dir, BridgePlugin.Id + ".cfg");
        const string legacy = "[General]\nEnabled = false\n[Workshop]\nkeep = preserved\n";
        File.WriteAllText(old, legacy);
        var plugin = new BridgePlugin();
        Check(plugin.Config.ConfigFilePath == current, "isolated config");
        ClientSession session = null;
        int attaches = 0, detaches = 0, reads = 0;
        Action Attach(ClientSession client)
        {
            session = client;
            attaches++;
            return () => detaches++;
        }
        int Bundles() => ++reads;

        var notices = new List<string>();
        plugin.Start(Attach, Bundles, new RoleDiscovery(notices.Add));
        var enabled = plugin.Config.Bind("General", "Enabled", true);
        var capture = plugin.Config.Bind("诊断", "空载采样", false);
        Check(!enabled.Value && File.ReadAllText(current) == legacy, "migration and disabled state");
        Reject<InvalidOperationException>(() => plugin.Start(Attach, Bundles));
        var other = new BridgePlugin();
        Reject<InvalidOperationException>(() => other.Start(Attach, Bundles));
        other.Unload();
        Check(attaches == 1 && detaches == 0, "duplicate ownership");
        Measure("disabled", session);
        enabled.Value = true;
        Measure("idle", session);
        Check(reads == 0, "idle bundle access");
        capture.Value = true;
        session.Tick();
        enabled.Value = false;
        session.Tick();
        enabled.Value = true;
        session.Tick();
        Check(reads == 2, "restart after disabling in mid-capture");
        session.Suspend();
        session.Tick();
        Check(reads == 3, "restart after suspension");
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < IdleSample.Warmup + IdleSample.Capacity - 1; i++) session.Tick();
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "managed sampling loop allocations");
        session.Tick();
        Measure("after capture", session);
        Check(notices.Count == 0, "empty SPT index should stay quiet");
        Check(reads == 4, "completed once");
        capture.Value = false;
        session.Tick();
        capture.Value = true;
        session.Tick();
        Check(reads == 5, "manual re-arm");
        plugin.Unload();
        plugin.Unload();
        session.Tick();
        Check(detaches == 1 && reads == 5, "unload idempotence");
        Check(File.ReadAllText(old) == legacy && File.ReadAllText(current).Contains("keep = preserved"),
            "user settings retained");

        Reject<ApplicationException>(() => plugin.Start(_ => throw new ApplicationException(), Bundles));
        Reject<InvalidOperationException>(() => plugin.Start(_ => null, Bundles));
        var reloaded = new BridgePlugin();
        int failedReads = 0;
        reloaded.Start(Attach, () => { failedReads++; throw new InvalidOperationException("not ready"); });
        Check(reloaded.Config.Bind("General", "Enabled", false).Value, "prefer existing config");
        for (int i = 0; i < 100; i++) session.Tick();
        Check(failedReads == 1, "no per-frame retries on unavailable bundle index");
        File.WriteAllText(current, "[General]\nEnabled = false\n[诊断]\n空载采样 = true\n");
        reloaded.Config.Reload();
        session.Tick();
        Check(!reloaded.Config.Bind("General", "Enabled", true).Value, "config reload");
        session.Dispose(); // Simulate Unity destroying the component before loader shutdown.
        reloaded.Unload();
        Check(detaches == 1, "already destroyed");
        File.Delete(current);
        File.Delete(old);
        var fresh = new BridgePlugin();
        fresh.Start(Attach, Bundles);
        Check(File.Exists(current) && fresh.Config.Bind("General", "Enabled", false).Value, "fresh install");
        fresh.Unload();
        File.Delete(current);
        File.Delete(Path.Combine(dir, "BepInEx.cfg"));
        Directory.Delete(dir);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void CheckLoadout(){
        var shotgun=new Key("clone-a","MP133");
        var other=new Key("clone-b","MP133");
        var pistol=new Key("clone-c","L6",Mount.Holster,false);
        var original=new Key("real-a","MP133",Mount.Sling);
        var l=new PreviewWeapons.Loadout{sling=shotgun,holster=pistol,complete=true};
        void Expect(Key hand,Mount expected,Match route,bool rifle=true){
            var m=l.Resolve(hand,rifle,out var via);
            Check(m==expected&&via==route,$"selected {m} by {via}, expected {expected} by {route}");
            foreach(var place in new[]{Mount.Sling,Mount.Back,Mount.Holster}){
                var key=l.At(place);
                if(!key.Known)continue;
                Check(l.Hide(place,key,hand,m,false)==(place==expected),"wrong visual "+place);
                Check(!l.Hide(place,key,hand,m,true),"dance "+place);
            }
        }
        // Reproduce .28: identical gun but unequal instance IDs in the copy.
        Check(original.id!=shotgun.id,"fixture must use regenerated IDs");
        Expect(original,Mount.Sling,Match.Source);
        Expect(new Key("real-a","MP133"),Mount.Sling,Match.UniqueTemplate);
        Expect(default,Mount.Sling,Match.SinglePrimary);
        Expect(default,Mount.None,Match.None,false);
        Expect(pistol,Mount.Holster,Match.Instance,false);
        Expect(new Key("real-c","L6",Mount.Holster,false),Mount.Holster,Match.Source,false);
        Expect(new Key("elsewhere","other"),Mount.None,Match.None);
        Check(l.Hide(Mount.Back,default,original,Mount.Sling,false),"empty alternate");
        Check(!l.Hide(Mount.Back,default,pistol,Mount.Holster,false),"pistol with primary");
        Check(l.Hide(Mount.Extra,default,original,Mount.Sling,false),"separate clone");
        Check(!l.Hide(Mount.Extra,default,original,Mount.Sling,true),"stowed clone");
        Check(!l.Hide(Mount.Extra,default,pistol,Mount.Holster,false),"sidearm");
        l.back=other;
        Check(!l.Hide(Mount.Extra,default,original,Mount.Sling,false),"same second gun");
        Expect(original,Mount.Sling,Match.Source);
        Expect(new Key("real-b","MP133",Mount.Back),Mount.Back,Match.Source);
        Expect(new Key("clone-b","MP133",Mount.Sling),Mount.Back,Match.Instance);
        Expect(new Key("real-b","MP133"),Mount.None,Match.None);
        Expect(default,Mount.None,Match.None);
        Check(!l.Hide(Mount.Back,default,original,Mount.Sling,false),"second gun");
        l.back=new Key("different","rifle");
        Expect(new Key("real-b","rifle"),Mount.Back,Match.UniqueTemplate);
        l.sling=default;
        Expect(default,Mount.Back,Match.SinglePrimary);
        l.complete=false;
        Expect(default,Mount.None,Match.None);
        Expect(new Key("real-b","rifle"),Mount.None,Match.None);
        Expect(l.back,Mount.Back,Match.Instance);
        Console.WriteLine("LOADOUT PASS clone, source, pistol, empty mount, dual, stow, unknown, incomplete");
    }

    static void ComparisonChecks()
    {
        var clip = default(UnityEngine.Matrix4x4);
        clip.m00 = clip.m11 = clip.m32 = 1;
        var centre = default(UnityEngine.Vector3);
        var extent = default(UnityEngine.Vector3);
        centre.z = 5;
        extent.x = extent.y = extent.z = 1;
        ResolveArea Project() => ResolveArea.Project(clip, centre, extent, .1f, 1024, 768);
        var middle = Project();
        Check(middle.Same(new ResolveArea(352, 256, 672, 512)), "outward projection padding");
        centre.x = 4;
        var right = Project();
        Check(right.right == 1024 && right.left > middle.right &&
              middle.Union(right).Same(new ResolveArea(352, 256, 1024, 512)), "multi-actor union");
        centre.x = 0;
        centre.z = 1;
        Check(Project().Pixels == 1024 * 768, "near plane must not crop");
        centre.z = 3;
        clip.m00 = float.NaN;
        Check(Project().Pixels == 1024 * 768, "non-finite projection must not crop");
        Console.WriteLine("PASS asymmetric union, near plane and invalid projection");
        var tile = new ResolveArea(10, 20, 30, 40);
        Check(!tile.Overlaps(new ResolveArea(30, 20, 40, 40)) &&
              !tile.Overlaps(new ResolveArea(10, 0, 30, 20)) &&
              tile.Overlaps(new ResolveArea(29, 39, 40, 50)) && tile.Overlaps(tile), "half-open partitions");
        var budget = new ActorShadows.Budget();
        Check(budget.BodySize(512, 14, 192) == 512 && budget.BodySize(512, 14, 191) == 256 &&
              budget.BodySize(512, 14, 239) == 256 && budget.BodySize(512, 14, 240) == 512 &&
              budget.BodySize(512, 5, 90) == 512 && budget.BodySize(512, 10, float.NaN) == 512 &&
              budget.BodySize(1024, 10, 120) == 1024, "body shadow hysteresis");
        Check(budget.HeadSize(1024, 5, 88) == 1024 && budget.HeadSize(1024, 5, 87) == 512 &&
              budget.HeadSize(1024, 5, 111) == 512 && budget.HeadSize(1024, 5, 112) == 1024 &&
              budget.HeadSize(1024, 3, 67) == 1024 && budget.HeadSize(2048, 5, 70) == 2048, "head shadow hysteresis");
        Console.WriteLine("PASS resolve partitions and independent shadow budgets");
        var adaptive=new ContactBudget();
        for(int i=0;i<300;i++)Check(!adaptive.Update(i%3==0?.045f:.016f,true),"transient frame reduced contacts");
        for(int i=0;i<30;i++)adaptive.Update(1f/35,true);
        Check(adaptive.Update(.25f,true) && adaptive.Update(.02f,true),"lost hysteresis on stall or dead band");
        for(int i=0;i<100;i++)adaptive.Update(1f/60,true);
        Check(!adaptive.Update(.02f,true),"failed contact recovery");
        for(int i=0;i<30;i++)adaptive.Update(1f/35,true);
        Check(!adaptive.Update(.03f,false) && !adaptive.Update(.03f,true),"failed manual reset");
        Console.WriteLine("PASS adaptive collision hysteresis and reset");
        var trace = new FrameTrace();
        Check(FrameTrace.Start() == 0, "trace active outside comparison");
        trace.Begin();
        trace.Work.Body = true;
        trace.Motion.Begin(110);
        trace.Motion.Write=.125;
        trace.Motion.Before=.02;trace.Motion.After=.03;trace.Motion.Upper=.04;trace.Motion.Hem=.05;
        trace.Motion.FitCycles=123;
        trace.AddMotion();
        trace.Motion.Begin(315);
        trace.AddMotion();
        Check(trace.Work.MotionNodes==425 && trace.Work.MotionSteps==2 && trace.Work.MotionWrite==.125, "motion accumulation");
        Check(trace.Work.MotionBefore==.02 && trace.Work.MotionAfter==.03 && trace.Work.MotionUpper==.04 &&
            trace.Work.MotionHem==.05 && trace.Work.MotionFitCycles==123 && trace.Work.HeapStart==0, "motion breakdown reset");
        trace.Work.Action = true;
        Check(trace.End().Route == "action" && FrameTrace.Current == null, "trace end");
        trace.Begin();
        Check(trace.Work.Route == "other" && trace.Work.MotionNodes==0 && trace.Work.MotionSteps==0, "previous route leaked");
        trace.Work.Hands = true;
        Check(trace.Work.Route == "hands", "first person route");
        trace.Work.Body = true;
        Check(trace.Work.Route == "mixed", "mixed route");
        trace.Cancel();
        Check(trace.End().Route == "other" && FrameTrace.Current == null, "cancel leaked trace");
        for (int i = 0; i < 32; i++) { trace.Begin(); trace.End(); }
        long baselineBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { trace.Begin(); trace.End(); }
        Check(GC.GetAllocatedBytesForCurrentThread() == baselineBytes, "frame trace allocated");
        Console.WriteLine("PASS trace capture, reset, cancellation and allocation");
        foreach (var local in new[] { false, true })
        {
            var bench = new FrameBench(4) { Project = local ? FrameBench.Local : FrameBench.All };
            bench.Step(new FrameSample { Ms = double.NaN });
            bench.Step(new FrameSample { Ms = double.PositiveInfinity });
            Check(bench.Elapsed == 0, "bad timer advanced benchmark");
            for (int phase = 0; phase < 4; ++phase)
            {
                var optimized = phase is 1 or 2;
                Check(bench.Phase == phase && bench.Warming && bench.Optimized == optimized &&
                      bench.Shared == (local || optimized), "wrong A/B mode");
                for (int i = 0; i < 300; ++i)
                    bench.Step(new FrameSample { Frame = i, Ms = 20, Targets = 1, Draws = 4,
                        Pixels = optimized ? 300 : 3000, Signature = i < 100 ? -1 : 42,
                        ShaderClips = local && optimized ? 1 : 0, NativeClips = !local && optimized ? 1 : 0,
                        Pooled = optimized ? 1 : 0, ExtraRegions = optimized ? 2 : 0,
                        BodyPixels = 262144, HeadPixels = 1048576, Casters = 58,
                        Stages = new StageSample { Body = true, Action = phase == 3,
                            Secondary = 1.75, Gaze = .125, Refreshes = 1, MotionSteps = 1, MotionNodes = 315, MotionChains = .625, MotionWrite = .05, MotionPairs = 17, MotionPasses = 2, MotionAfter=.375, MotionUpper=.125, MotionFitCycles=710, ThreadCycles=850, HeapStart=42, HeapEnd=41 },
                        Moved = i < 100 || (local && phase == 3 && i == 299) });
            }
            Check(bench.Done, "comparison incomplete");
            var report = bench.Report("test", out var summary);
            Check(report.Contains("相机位置") == local && !report.Contains("可见角色发生变化") &&
                  report.Contains("50.000") && summary.Length > 0, "comparison report quality flags");
            using var writer = new StringWriter();
            bench.Csv(writer);
            var rows = writer.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Check(rows.Length == 801, "comparison warmup included in output");
            static string Legacy(string line) => string.Join(",", line.Split(',').Take(25));
            Check(rows[0].EndsWith("," + StageSample.Columns) &&
                  rows.All(line => line.Split(',').Length == 25 + StageSample.Columns.Split(',').Length) &&
                  rows[1].Split(',')[25] == "body" && rows[800].Split(',')[25] == "action" &&
                  rows[1].Split(',')[36] == "1.7500" && rows[1].Split(',')[39] == "0.1250" &&
                  report.Contains("body   600 帧") && report.Contains("action   200 帧") &&
                  report.Contains("战局显示状态发生变化") && report.Contains("碰撞写回") &&
                  rows[1].EndsWith(",0.0000,0.6250,0.0000,0.0000,0.0000,0.0000,0.0500,1,315,0,0,0,17,2,0.0000,0.3750,0.1250,0.0000,710,850,42,41,0,0.0000"), "stage breakdown");
            Check(Legacy(rows[0]).EndsWith(",native_clips,shader_clips,pooled_targets,extra_regions,body_shadow_pixels,head_shadow_pixels,shadow_draws") &&
                  Legacy(rows[1]).EndsWith(",0,0,0,0,262144,1048576,58") &&
                  Legacy(rows[201]).EndsWith((local ? ",0,1" : ",1,0") + ",1,2,262144,1048576,58") &&
                  report.Contains("身体阴影 0.262 MP") &&
                  report.Contains(local ? "着色器裁剪 400" : "原生裁剪 400"), "resolve mode tracking");
            for (int phase = 0; phase < 4; ++phase)
                Check(rows[1 + phase * 200].StartsWith($"{phase + 1},{"ABBA"[phase]},100,20.000,"),
                    "comparison mode or first frame");
        }
        foreach (var project in new[] { FrameBench.Pool, FrameBench.Partition, FrameBench.Shadows })
        {
            var bench = new FrameBench(1) { Project = project };
            for (int phase = 0; phase < 4; phase++)
            {
                bool b = phase is 1 or 2;
                Check(bench.Shared && bench.Optimized == b, "budget phase");
                if (project == FrameBench.Pool)
                    Check(bench.UsePool(!b) == b && !bench.UsePartition(true) && bench.ShadowOverride == null, "isolated pool");
                if (project == FrameBench.Partition)
                    Check(bench.UsePool(false) && bench.UseLocal(false) && bench.UsePartition(!b) == b && bench.ShadowOverride == null, "isolated partition");
                if (project == FrameBench.Shadows)
                    Check(bench.ShadowOverride == b && !bench.UsePool(false) && bench.UsePartition(true), "isolated shadows");
                bench.Step(new FrameSample { Ms = 2000 });
                bench.Step(new FrameSample { Ms = 1000 });
            }
        }
        Console.WriteLine("PASS workshop ABBA, local composite, warmup, camera motion and CSV");
    }

    // Resolve the installed interop overloads without installing patches or
    // executing game code. A valid method name alone misses ref/return drift.
    static void PatchChecks()
    {
        var client = typeof(BridgePlugin).Assembly;
        const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        const BindingFlags callbacks = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var patches = client.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(ModulePatch))).ToArray();
        Check(patches.Length == 29, "Review 5.0 patch inventory");
        var seen = new HashSet<(MethodInfo, bool)>();
        foreach (var type in patches)
        {
            Check(type.IsDefined(typeof(IgnoreAutoPatchAttribute)), type.Name + " must follow the owning session");
            var patch = (ModulePatch)Activator.CreateInstance(type, true);
            var target = type.GetMethod("GetTargetMethod", instance)?.Invoke(patch, null) as MethodInfo;
            Check(target != null && !target.ContainsGenericParameters, type.Name + " unresolved");
            Check(target.DeclaringType != typeof(MenuPlayerPoser), "do not rely on shared/inlined poser callbacks");
            var callbacksForType = type.GetMethods(callbacks).Where(m =>
                m.IsDefined(typeof(PatchPrefixAttribute)) || m.IsDefined(typeof(PatchPostfixAttribute))).ToArray();
            Check(callbacksForType.Length != 0, type.Name + " callback missing");
            foreach (var callback in callbacksForType)
            {
                bool prefix = callback.IsDefined(typeof(PatchPrefixAttribute));
                Check(seen.Add((target, prefix)), type.Name + " duplicate registration");
                Check(callback.ReturnType == typeof(void) || prefix && callback.ReturnType == typeof(bool), type.Name);
                foreach (var arg in callback.GetParameters())
                {
                var expects = arg.Name switch
                {
                    "__instance" when !target.IsStatic => target.DeclaringType,
                    "__result" => target.ReturnType,
                    string n when n.StartsWith("__") && int.TryParse(n.AsSpan(2), out int index)
                        => target.GetParameters()[index].ParameterType,
                    _ => throw new Exception(type.Name + " unknown " + arg.Name)
                };
                Check((arg.ParameterType.IsByRef ? arg.ParameterType.GetElementType() : arg.ParameterType) == expects,
                    $"{type.Name} {arg.Name}: {arg.ParameterType} vs {expects}");
                }
            }
        }
        using var image = AssemblyDefinition.ReadAssembly(client.Location);
        foreach (var method in image.MainModule.GetMemberReferences())
            if (method.DeclaringType?.FullName == "HarmonyLib.Harmony" &&
                method.Name is "Patch" or "PatchAll" or "UnpatchSelf" or ".ctor")
                throw new Exception("Direct Harmony call in client " + method);
        Console.WriteLine($"PASS {patches.Length} SPT ModulePatch targets, callbacks and ownership");
    }

    static void WorkshopChecks()
    {
        ComparisonChecks();
        const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.DeclaredOnly;
        static void Expect(Type owner, string method, params Type[] args)
        {
            Check(owner.GetMethod(method, declared, null, args, null) != null,
                "IL2CPP workshop method missing " + owner.FullName + "." + method);
        }
        Expect(typeof(EFT.PlayerBody.SlotView), "DestroyCurrentModel");
        Expect(typeof(EFT.PlayerBody.SlotView), "CreateAndParent", typeof(EFT.PlayerBody), typeof(UnityEngine.GameObject));
        Expect(typeof(EFT.UI.PlayerModelView), "OnLoadingCompleted");
        Expect(typeof(EFT.Player), "Dispose");
        Expect(typeof(BodyPartCollider), "get_RealCenter");
        Expect(typeof(PlayerBones), "get_ArmorPlateColliders");
        Expect(typeof(EFT.Player.FirearmController), "get_CurrentOperation");
        Expect(typeof(EFT.PlayerBody), "Dispose");
        Expect(typeof(EFT.PlayerBody), "UpdatePlayerRenders", typeof(EFT.EPointOfView), typeof(EFT.EPlayerSide));
        Expect(typeof(EFT.Player), "OnDead", typeof(EFT.EDamageType));
        Expect(typeof(EFT.GameWorld), "Dispose");
        Expect(typeof(EFT.GameWorld), "get_AllAlivePlayersList");
        Expect(typeof(EFT.CameraControl.ICameraManager), "get_Camera");
        Expect(typeof(EFT.InputSystem.InputManager), "Update");
        Expect(typeof(EFT.InputSystem.InputPreset), "UpdateInput",
            typeof(Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand>),
            typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>), typeof(float));
        Console.WriteLine("PASS IL2CPP workshop input and equipment method signatures");
        CheckLoadout();
        var mouse = new StudioPointer();
        Check(mouse.Blocks(1, true, 1, 1, 0, false) &&
              mouse.Blocks(2, false, 1, 0, 0, false) &&
              mouse.Blocks(3, false, 0, 0, 1, false) &&
              !mouse.Blocks(4, false, 1, 1, 0, false) &&
              !mouse.Blocks(5, true, 1, 0, 0, false), "workshop drag ownership");
        mouse.Reset();
        Check(!mouse.TryRead(5, out _) && mouse.Blocks(5, false, 0, 0, 0, true), "focus reset and modal");
        Check(StudioPointer.Modal(true, true, false, false) && !StudioPointer.Modal(true, true, true, false),
            "inventory background");
        Check(WorkshopRuntime.ReleaseEdge(EFT.InputSystem.ECommand.EndSprinting) &&
              WorkshopRuntime.ReleaseEdge(EFT.InputSystem.ECommand.VaultingEnd) &&
              !WorkshopRuntime.ReleaseEdge((EFT.InputSystem.ECommand)(-1)), "movement releases");
        var slots = Enum.GetValues<EFT.InventoryLogic.EquipmentSlot>().Select(WorkshopRuntime.SlotBit)
            .Where(bit => bit != 0).Distinct().Order().ToArray();
        Check(slots.SequenceEqual(Enumerable.Range(0, 12).Select(i => 1 << i)), "all equipment groups");
        for (int i = 0; i < slots.Length; i++)
            Check(OutfitPolicy.Hidden(true, false, i, false) && OutfitPolicy.Hidden(false, false, i, true) &&
                  !OutfitPolicy.Hidden(false, false, i, false) &&
                  OutfitPolicy.Hidden(false, true, i, true) == (i < 9), "gear priority " + i);
        Check(StudioSection.Map(false, "Optics.Test", "enabled", "眼部", "眼部效果").tab == "眼睛" &&
            StudioSection.Map(true, "界面", "工坊快捷键", "", "").quick != 0, "workshop navigation");
        Check(OutfitCatalog.MenuScreen(EFT.UI.Screens.EEftScreenType.Inventory) &&
              !OutfitCatalog.MenuScreen((EFT.UI.Screens.EEftScreenType)(-1)), "fail closed outside menus");
        Console.WriteLine("PASS workshop pointer, input, navigation, equipment priorities and menu restrictions");
    }

    static void CheckSteadyStyle(PortraitConfiguration rendering, int count)
    {
        for (int i = 0; i < count; ++i)
            if (rendering.Refresh()) throw new InvalidOperationException("unexpected style refresh");
    }

    static void Measure(string mode, ClientSession client)
    {
        for (int i = 0; i < 100000; i++) client.Tick();
        const int n = 1000000;
        long start = Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < n; i++) client.Tick();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds / n;
        Console.WriteLine($"{mode} {n} managed ticks: {bytes} B, {ns:F2} ns/tick");
        Check(bytes == 0, "steady-state managed allocations");
    }

    static void Timing()
    {
        var sample = new IdleSample();
        Reject<InvalidOperationException>(() => sample.Report());
        long now = 0;
        for (int i = 0; i < IdleSample.Warmup; i++) Check(!sample.Record(now += Stopwatch.Frequency), "warmup");
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i <= IdleSample.Capacity; i++)
            Check(sample.Record(now += i * Stopwatch.Frequency / 1000) == (i == IdleSample.Capacity), "window");
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "sampling allocations");
        Check(!sample.Record(now), "bounded capture");
        string result = sample.Report();
        Check(result.Contains("mean=300.500 ms P50=300.000 P95=570.000 P99=594.000 max=600.000 low1=1.67 fps"), result);
    }
}
