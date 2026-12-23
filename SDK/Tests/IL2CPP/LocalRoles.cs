using System.Reflection;
using System.Runtime.Loader;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;

namespace CharacterBridge.Tests;

internal static class LocalRoles
{
    public static void Run()
    {
        // Only the two repository-built binaries. No server, profile or bundle
        // supplies a file name, assembly identity or type.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../RolePacks"));
        foreach (string id in new[] { "Daniya", "Perlica" })
        {
            var path = Path.Combine(root, id, "bin", "Release", "net10.0", $"LocalRole.{id}.dll");
            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            var entry = assembly.GetType($"LocalRoles.{id}Entry", true);
            if (entry.BaseType != typeof(BasePlugin)) throw new InvalidDataException(id + " plugin base");
            var module = (RoleModule)Activator.CreateInstance(assembly.GetType($"CharacterBridge.{id}Module", true));
            RoleModule.Register(id, module);
            try
            {
                var file = new ConfigFile(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N") + ".cfg"), false)
                    { SaveOnConfigSet = false };
                var role = new RoleSettings { label = id };
                var bindings = new WorkshopRuntime.RoleBindings(file, id, role);
                if (id == "Daniya")
                {
                    var fields = new Dictionary<string,string> {
                        ["gem"]="GemGrams", ["link"]="LinkGrams", ["flex"]="Flex",
                        ["drag"]="Drag", ["swing"]="Swing", ["wind"]="WindGain"
                    };
                    if (file.Keys.Count(k => k.Section == "Physics.Daniya") != fields.Count)
                        throw new InvalidDataException("Physics schema");
                    foreach (var (key,name) in fields)
                    {
                        var type = assembly.GetType("CharacterBridge.Daniya" + (key == "wind" ? "Drape" : "Pendant"), true);
                        var field = type.GetField(name, BindingFlags.Public | BindingFlags.Static);
                        if (!file.TryGetEntry<float>("Physics.Daniya", key, out var slider))
                            throw new InvalidDataException("Missing slider " + key);
                        var range = (AcceptableValueRange<float>)slider.Description.AcceptableValues;
                        foreach (var value in new[] { range.MinValue, range.MaxValue, (float)slider.DefaultValue })
                        {
                            slider.Value = value;
                            bindings.Sync(null, null, true);
                            if (!value.Equals(field.GetValue(null))) throw new InvalidDataException("No effect " + key);
                        }
                    }
                    Console.WriteLine("PASS Daniya physics: six solver fields, min/max/reset");
                }
                else if (file.Keys.Any(k => k.Section == "Physics.Perlica"))
                    throw new InvalidDataException("Parameters leaked across roles");
                if (File.Exists(file.ConfigFilePath)) throw new InvalidDataException("Settings written by test");
            }
            finally { RoleModule.Unregister(id, module); }
            if (RoleModule.Find(id) != null) throw new InvalidDataException(id + " unregister");
            Console.WriteLine($"PASS local role {id} registration and release");
        }
    }
}
