using System.Reflection;
using System.Runtime.Loader;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using SPTushonka.Custom.Models;
using SPTushonka.Custom.Utils;
using BepInEx.Unity.IL2CPP;
using CharacterBridge;
using EFT.InputSystem;
using Mono.Cecil;

internal static class DanceTests
{
    static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException(reason);
    }

    static void Controls(string root, Type plugin)
    {
        string path = Path.Combine(root, "test.cfg");
        var config = new ConfigFile(path, false) { SaveOnConfigSet = false };
        using var workshop = new WorkshopRuntime(config, _ => { });
        var expected = new Dictionary<string, string[]>
        {
            ["动作"] = ["原版与兼容骨架", "切换舞步"],
            ["装备适配"] = ["跳舞时隐藏枪械装备"],
            ["动作镜头"] = ["第三人称舞蹈沿用游戏镜头", "视角过渡时长（秒）", "跳舞朝向"],
            ["动作视线"] = ["主界面舞蹈注视", "战局舞蹈注视", "跳舞时看向摄像机"],
            ["动作仓库"] = ["白模缩略图", "悬停预览"],
            ["动作音频"] = ["音量 (%)", "开始衰减距离 (米)", "静音距离 (米)"]
        };
        void Verify(bool present)
        {
            foreach (var (section, keys) in expected)
                foreach (string key in keys)
                    Check(config.ContainsKey(new ConfigDefinition(section, key)) == present, key);
        }
        Verify(false);
        // Native startup needs a player. Run the production control binder independently.
        var provider = (IPerformance)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(plugin);
        var bind = plugin.GetMethod("BindControls", BindingFlags.Instance | BindingFlags.NonPublic)
                         .CreateDelegate<Action<WorkshopRuntime>>(provider);
        try
        {
            workshop.RegisterPerformance(provider, bind);
            Verify(true);
            Check(!config.SaveOnConfigSet && !config.ContainsKey(new ConfigDefinition("联机跟跳", "跟跳按键")), "optional scope");
            Check(provider.Gaze(true) && provider.Gaze(false) && !provider.HideCarried, "initial action switches");
            config.Bind("动作视线", "战局舞蹈注视", true).Value = false;
            config.Bind("装备适配", "跳舞时隐藏枪械装备", false).Value = true;
            Check(provider.Gaze(true) && !provider.Gaze(false) && provider.HideCarried, "action switch consumers");
            config.Bind("动作视线", "跳舞时看向摄像机", true).Value = false;
            Check(!provider.Gaze(true) && !provider.Gaze(false), "global gaze override");
        }
        finally { workshop.stage = null; }
        Console.WriteLine("PASS 14 optional controls, no Dance bindings in Core, gaze and equipment consumers");
    }

    static void Discovery(string root, Func<string,bool> accepts)
    {
        const string key = "characterbridge/actions/pilot.bundle";
        const uint crc = 0xCBF43926;
        Check(accepts(key) && !accepts("characterbridge/actions/../pilot.bundle") &&
              !accepts("characterbridge/pilot.bundle") && !RoleDiscovery.RoleKey(key), "action namespace");
        string file = Path.Combine(root, "SPT_Runtime/user/cache/bundles", crc.ToString("X8"), key);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, "123456789");
        BundleManager.Bundles[key] = new BundleItem(key, crc, [], "user/mods/test");
        try
        {
            var checkedFiles = RoleDiscovery.Scan(new(), default, accepts);
            Check(checkedFiles[key].Ready && RoleDiscovery.StillCurrent(key, checkedFiles[key].File),
                  "verified action fixture " + checkedFiles[key].Problem);
            Check(RoleDiscovery.Scan(new(), default).Count == 0, "role index ingested action");
            File.AppendAllText(file, "!");
            Check(!RoleDiscovery.StillCurrent(key, checkedFiles[key].File) &&
                RoleDiscovery.Scan(checkedFiles, default, accepts)[key].Problem == "CRC mismatch", "changed action file");
            var manifest = new RoleDiscovery(_ => { }, accepts);
            manifest.Tick();
            manifest.Suspend();
            Check(!manifest.HasVerified && !manifest.TryVerified(key, out _), "cancelled file scan");
        }
        finally { BundleManager.Bundles.TryRemove(key, out _); }
        File.Delete(file);
        string cache = Path.Combine(root, "SPT_Runtime/user/cache/bundles");
        foreach (var sub in new[] { "CBF43926/characterbridge/actions", "CBF43926/characterbridge", "CBF43926" })
            Directory.Delete(Path.Combine(cache, sub));
        foreach (var sub in new[] { "SPT_Runtime/user/cache/bundles", "SPT_Runtime/user/cache", "SPT_Runtime/user", "SPT_Runtime" })
            Directory.Delete(Path.Combine(root, sub));
        Console.WriteLine("PASS action manifest, CRC, changed file, cancellation and role separation");
    }

    internal static void Run(string loader, string path)
    {
        var root = Directory.CreateTempSubdirectory("cb-wheel-").FullName;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        typeof(BepInEx.Paths).GetProperty("GameRootPath", flags).SetValue(null, root);
        typeof(BepInEx.Paths).GetProperty("ConfigPath", flags).SetValue(null, root);
        typeof(BepInEx.Paths).GetProperty("BepInExConfigPath", flags).SetValue(null, Path.Combine(root, "BepInEx.cfg"));
        using var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(loader);
        resolver.AddSearchDirectory(Path.GetDirectoryName(path));
        using var library = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver });
        var plugin = library.MainModule.Types.Single(t => t.BaseType?.FullName == typeof(BasePlugin).FullName);
        var meta = BaseChainloader<BasePlugin>.ToPluginInfo(plugin, path);
        Check(meta.Metadata.GUID == BridgePlugin.Id + ".dance" && meta.Metadata.Version.ToString() == BridgeRelease.Version &&
            meta.Dependencies.Single().DependencyGUID == BridgePlugin.Id && meta.Processes.Single().ProcessName == "EscapeFromTarkov.exe",
            "Dance loader contract");
        Check(!typeof(BridgePlugin).Assembly.GetReferencedAssemblies().Any(a => a.Name.Contains("Dance")), "mandatory add-on");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        Type Get(string name) => assembly.GetType("CharacterBridge." + name, true);
        Check(typeof(IPerformance).IsAssignableFrom(Get("DancePlugin")), "provider contract");
        var format = (System.Text.Json.JsonSerializerOptions)Get("Library")
            .GetField("Fields", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        const string json = """
          {"profile":"*","items":[{"id":32,"name":"Fixture","clip":"Track","data":{"frames":4},
          "signature":321,"props":[{"key":"item","parents":[-1,0],"animated":true}]}]}
          """;
        var book = System.Text.Json.JsonSerializer.Deserialize(json, Get("Library"), format);
        var entry = ((Array)Get("Library").GetField("items").GetValue(book)).GetValue(0);
        var emote = Get("Emote");
        Check((int)emote.GetField("id").GetValue(entry) == 32 &&
              (uint)emote.GetField("signature").GetValue(entry) == 0 &&
              emote.GetField("data").GetValue(entry) == null &&
              ((Array)emote.GetField("props").GetValue(entry)).Length == 1, "authored fields only");
        Controls(root, Get("DancePlugin"));
        Discovery(root, Get("Library").GetMethod("IsKey").CreateDelegate<Func<string, bool>>());
        var cancel = Get("DanceInput").GetMethod("Cancel").CreateDelegate<Func<bool,bool,bool,List<ECommand>,bool>>();
        var input = new List<ECommand>();
        Check(!cancel(true, true, false, input), "mouse interrupt");
        foreach (var key in new[] { ECommand.Jump, ECommand.ToggleDuck, ECommand.ToggleProne })
        {
            input.Clear();
            input.Add(key);
            Check(cancel(false, false, false, input) && !cancel(false, false, true, input), "interrupt guard " + key);
        }
        var store = Get("AccountWheelStore");
        var fileFor = store.GetMethod("PathFor").CreateDelegate<Func<string,string,string>>();
        string file = fileFor(root, "local-123");
        var read = store.GetMethod("Open");
        var empty = Array.CreateInstance(Get("Emote"), 0);
        var layout = read.Invoke(null, [file, empty]);
        var slots = (int[])layout.GetType().GetField("slots").GetValue(layout);
        slots[63] = 254;
        store.GetMethod("Write").Invoke(null, [file, layout, true]);
        var saved = read.Invoke(null, [file, empty]);
        Check(((int[])saved.GetType().GetField("slots").GetValue(saved))[63] == 254 && File.Exists(file + ".bak"),
              "layout round trip");
        Check(fileFor(root, "../bad") == null && fileFor(root, "0") == null &&
              fileFor(root, "other") != file, "account isolation");
        foreach (var invalid in new[] { "{}", "{\"page\":0}", "{\"page\":1,\"slots\":[1]}" })
        {
            File.WriteAllText(file, invalid);
            try { read.Invoke(null, [file, empty]); throw new Exception("accepted incomplete layout"); }
            catch (TargetInvocationException error) when (error.InnerException is InvalidDataException) { }
            Check(File.ReadAllText(file) == invalid, "overwritten invalid layout");
        }
        File.Delete(file);
        File.Delete(file + ".bak");
        Directory.Delete(Path.GetDirectoryName(file));
        Directory.Delete(Path.Combine(root, "CharacterBridge", "accounts"));
        Directory.Delete(Path.Combine(root, "CharacterBridge"));
        File.Delete(Path.Combine(root, "BepInEx.cfg"));
        Directory.Delete(root);
        Console.WriteLine("DANCE PASS discovery, optional provider, native commands, per-account wheel, backup and invalid data");
    }
}
