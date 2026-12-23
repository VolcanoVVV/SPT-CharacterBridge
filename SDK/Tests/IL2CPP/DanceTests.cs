using System.Reflection;
using System.Runtime.Loader;
using BepInEx.Bootstrap;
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
