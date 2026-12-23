using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CharacterBridge.Tests;

[BepInPlugin("com.volcano.characterbridge.rigcheck", "CharacterBridge Rig Check", BridgeRelease.Version)]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class RigCheck : BasePlugin
{
    private MenuDriver driver;
    public override void Load()
    {
        var root = Path.GetDirectoryName(GetType().Assembly.Location);
        var marker = Path.Combine(root, "started");
        if (!File.Exists(Path.Combine(root, "pilots.txt")) || File.Exists(marker)) return;
        var journal = new ProbeJournal(marker, GetType().Module.ModuleVersionId);
        try
        {
            driver = AddComponent<MenuDriver>();
            driver.Session = new MenuCheck(root, journal, s => Log.LogInfo(s), s => Log.LogError(s));
            Log.LogInfo("P4 waiting for active MenuScreen");
        }
        catch { journal.Dispose(); throw; }
    }

    public override bool Unload()
    {
        if (driver) Object.Destroy(driver);
        return true;
    }
}

public sealed class MenuDriver : MonoBehaviour
{
    public MenuDriver(IntPtr ptr) : base(ptr) { }
    internal MenuCheck Session;
    private void LateUpdate()
    {
        if (Session?.Tick() == false) Object.Destroy(this);
    }
    private void OnDestroy()
    {
        Session?.Dispose();
        Session = null;
    }
}

internal sealed class MenuCheck : IDisposable
{
    private readonly Action<string> log, fail;
    private readonly ProbeJournal journal;
    private readonly string root;
    private readonly MenuGate gate = new(Environment.TickCount64);
    private GameObject menu;
    private bool running;
    private IEnumerator<int> steps;

    internal MenuCheck(string root, ProbeJournal journal, Action<string> info, Action<string> error)
    {
        this.root = root;
        this.journal = journal;
        log = message => { info(message); journal.Write(message); };
        fail = message =>
        {
            error(message);
            try { journal.Write(message); }
            catch (IOException e) { error("P4 journal " + e.Message); }
        };
    }

    internal bool Tick()
    {
        try
        {
            long now = Environment.TickCount64;
            if (!menu && gate.SearchDue(now))
                menu = Object.FindFirstObjectByType(Il2CppType.Of<EFT.UI.MenuScreen>())?.Cast<Component>().gameObject;
            bool visible = menu && menu.activeInHierarchy;
            if (!visible) menu = null;
            switch (gate.Observe(now, visible))
            {
                case MenuGate.State.TimedOut:
                    throw new TimeoutException("Menu probe exceeded five minutes");
                case MenuGate.State.Waiting:
                    if (running) log("P4 paused, waiting for active MenuScreen");
                    running = false;
                    return true;
            }
            if (!running) log(steps == null ? "P4 active MenuScreen, starting isolated checks" : "P4 resumed on MenuScreen");
            running = true;
            steps ??= Run();
            return steps.MoveNext();
        }
        catch (Exception e)
        {
            fail("P4 FAIL " + e);
            Dispose();
            return false;
        }
    }

    public void Dispose()
    {
        try { steps?.Dispose(); }
        catch (Exception e) { fail("P4 cleanup " + e); }
        steps = null;
        try { journal.Dispose(); }
        catch (IOException e) { fail("P4 journal close " + e.Message); }
    }

    private IEnumerator<int> Run()
    {
        var pilots = File.ReadAllLines(Path.Combine(root, "pilots.txt"));
        var paths = File.ReadAllLines(Path.Combine(root, "hand.paths"));
        if (pilots.Length != 2 || paths.Length == 0) throw new InvalidDataException("Missing pilot input");
        var routes = new HashSet<string>(pilots, StringComparer.Ordinal);
        if (!routes.Contains("daniya rest") || !routes.Contains("perlica host"))
            throw new InvalidDataException("Expected distinct Daniya/rest and Perlica/host inputs");
        foreach (string pilot in pilots)
        {
            string[] pair = pilot.Split(' ');
            if (pair.Length != 2 || !RoleDiscovery.RoleKey("characterbridge/" + pair[0] + ".bundle"))
                throw new InvalidDataException("Invalid pilot");
            string id = pair[0];
            AssetBundle pack = null, hands = null;
            AssetBundleCreateRequest request = null;
            try
            {
                log("P4 opening " + id);
                request = AssetBundle.LoadFromFileAsync(Path.Combine(root, id, "model.bundle"));
                while (!request.isDone) yield return 0;
                pack = request.assetBundle;
                request = null;
                if (!pack) throw new InvalidDataException("Missing display bundle");
                request = AssetBundle.LoadFromFileAsync(Path.Combine(root, id, "hands.bundle"));
                while (!request.isDone) yield return 0;
                hands = request.assetBundle;
                request = null;
                if (!hands) throw new InvalidDataException("Missing hand bundle");
                var (profile, avatar) = RigMetadata.FromBundle(pack, "characterbridge/" + id + ".bundle");
                string address = hands.GetAllAssetNames().Single(a => a.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase));
                var prefab = hands.LoadAsset(address, Il2CppType.Of<GameObject>()).Cast<GameObject>();
                var mesh = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMesh;
                if (!mesh || mesh.name != profile.firstPerson || profile.hands == null)
                    throw new InvalidDataException("Profile / mesh mismatch");
                log($"P4 {profile.id} vertices={avatar.sharedMesh.vertexCount} hands={mesh.vertexCount} joints={profile.joints.Length}");
                var sample = new GameObject("CharacterBridge isolated rig");
                sample.SetActive(false);
                try
                {
                    using var test = new HandExercise(sample, paths, mesh, avatar, profile, pair[1]);
                    for (int i = 0; i <= 30; i++)
                    {
                        test.Step(i);
                        yield return 0;
                    }
                    string palm = test.Error.HasValue ? $"{test.Error.Value:F7}m" : "n/a";
                    log($"P4 {profile.id} {pair[1]} motion={test.Distance:F6}m palm={palm} frames=31");
                }
                finally { Object.Destroy(sample); }
                yield return 0;
            }
            finally
            {
                // Aborted while loading. Unity cannot cancel a bundle request.
                try { if (request != null && request.assetBundle is { } pending && pending) pending.Unload(true); }
                finally
                {
                    try { if (hands) hands.Unload(true); }
                    finally { if (pack) pack.Unload(true); }
                }
            }
            log("P4 restored and unloaded " + id);
            yield return 0;
        }
        log("P4 PASS both isolated hand rigs");
        var upper = File.ReadAllLines(Path.Combine(root, "upper.paths"));
        foreach (string pilot in pilots)
            foreach (int step in RunBody(pilot.Split(' ')[0], upper)) yield return step;
        log("P4 PASS both isolated bodies restored and unloaded");
    }

    private IEnumerable<int> RunBody(string id, string[] paths)
    {
        log("P4 opening body " + id);
        var names = new[] { "model", "head", "top", "bottom" };
        var bundles = new AssetBundle[names.Length];
        AssetBundleCreateRequest request = null;
        try
        {
            for (int i = 0; i < names.Length; i++)
            {
                request = AssetBundle.LoadFromFileAsync(Path.Combine(root, id, names[i] + ".bundle"));
                while (!request.isDone) yield return 0;
                bundles[i] = request.assetBundle;
                request = null;
                if (!bundles[i]) throw new InvalidDataException($"Missing {id}/{names[i]}");
            }
            var profile = CharacterAsset.ReadDisplay(bundles[0], CharacterAsset.Key(id), out var assets);
            var parts = new Mesh[3];
            for (int i = 0; i < parts.Length; i++)
            {
                var bundle = bundles[i + 1];
                var address = bundle.GetAllAssetNames().Single(a => a.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase));
                parts[i] = RigAssets.Load<GameObject>(bundle, address).GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMesh;
            }
            foreach (int frame in BodyExercise.Run(profile, assets.Prefab, paths, parts)) yield return frame;
            log($"P4 {profile.id} body motion=0.060m frames=31 host restored");
            yield return 0; // Allow deferred Destroy on the body and host before unloading.
            var shader = CharacterAsset.ResolveRenderer(profile, bundles[0], null, assets.Avatar);
            log($"P4 {profile.id} renderer validated {shader.name}");
            yield return 0;
        }
        finally
        {
            Exception failure = null;
            try { if (request != null && request.assetBundle is { } pending && pending) pending.Unload(true); }
            catch (Exception e) { failure = e; }
            for (int i = bundles.Length - 1; i >= 0; i--)
            {
                try { if (bundles[i]) bundles[i].Unload(true); }
                catch (Exception e) { failure ??= e; }
            }
            if (failure != null) throw new InvalidOperationException("Body unload " + id, failure);
        }
        log("P4 unloaded body " + id);
        yield return 0;
    }
}
