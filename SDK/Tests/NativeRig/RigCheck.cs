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
        driver = AddComponent<MenuDriver>();
        driver.Session = new MenuCheck(root, s => Log.LogInfo(s), s => Log.LogError(s));
        Log.LogInfo("P4 waiting for a loaded OverallScreen character preview");
    }

    public override bool Unload()
    {
        if (driver)
        {
            driver.Stop();
            Object.Destroy(driver);
        }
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
    private void OnDisable() => Stop();
    private void OnDestroy() => Stop();
    internal void Stop()
    {
        Session?.Dispose();
        Session = null;
    }
}

internal sealed class MenuCheck : IDisposable
{
    private readonly Action<string> log, fail;
    private ProbeJournal journal;
    private readonly string root;
    private readonly MenuGate gate = new(Environment.TickCount64);
    private EFT.UI.OverallScreen overview;
    private EFT.UI.PlayerModelView preview;
    private EFT.PlayerBody body;
    private bool running;
    private bool live;
    private IEnumerator<int> steps;

    internal MenuCheck(string root, Action<string> info, Action<string> error)
    {
        this.root = root;
        log = message => { info(message); journal?.Write(message); };
        fail = message =>
        {
            error(message);
            try { journal?.Write(message); }
            catch (IOException e) { error("P4 journal " + e.Message); }
        };
    }

    internal bool Tick()
    {
        try
        {
            long now = Environment.TickCount64;
            if (!overview && gate.SearchDue(now))
                overview = OverviewView.Find();
            if (overview && !overview.gameObject.activeInHierarchy) overview = null;
            var current = OverviewView.Read(overview, out var actor);
            if (live && (!current || !actor || current != preview || actor != body))
                throw new OperationCanceledException("Active overview changed, ending temporary display");
            if (current != preview || actor != body)
            {
                gate.Observe(now, false);
                preview = current;
                body = actor;
            }
            bool visible = body;
            switch (gate.Observe(now, visible))
            {
                case MenuGate.State.TimedOut:
                    if (journal == null)
                    {
                        log("P4 skipped, no stable overview preview during this startup");
                        return false;
                    }
                    throw new TimeoutException("Overview preview probe exceeded five minutes");
                case MenuGate.State.Waiting:
                    if (running) log("P4 paused, waiting for loaded OverallScreen preview");
                    running = false;
                    return true;
            }
            if (!running)
            {
                journal ??= new ProbeJournal(Path.Combine(root, "started"), GetType().Module.ModuleVersionId);
                var renderers = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                int bound = renderers.Count(s => s && s.sharedMesh && s.rootBone);
                log($"P4 OverallScreen preview loaded, skinned renderers={renderers.Length} rooted={bound}");
            }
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
        try { journal?.Dispose(); }
        catch (IOException e) { fail("P4 journal close " + e.Message); }
    }

    private IEnumerator<int> Run()
    {
        var pilots = File.ReadAllLines(Path.Combine(root, "pilots.txt"));
        live = pilots.Length == 3 && pilots[2] == "live-overview-v1";
        if (live) Array.Resize(ref pilots, 2);
        var paths = File.ReadAllLines(Path.Combine(root, "hand.paths"));
        if (pilots.Length != 2 || paths.Length == 0) throw new InvalidDataException("Missing pilot input");
        var routes = new HashSet<string>(pilots, StringComparer.Ordinal);
        if (!routes.Contains("daniya rest") || !routes.Contains("perlica recovered"))
            throw new InvalidDataException("Expected distinct Daniya/rest and Perlica/recovered inputs");
        var upper = File.ReadAllLines(Path.Combine(root, "upper.paths"));
        if (live)
        {
            log("P4 live overview trial, temporary display only");
            foreach (var pilot in pilots)
                foreach (int frame in RunBody(pilot.Split(' ')[0], upper)) yield return frame;
            log("P4 PASS both live overview rigs restored and unloaded");
            yield break;
        }
        foreach (int step in ProbeBatch.Run(pilots, "both isolated hand rigs", pilot => RunHand(pilot, paths), log, fail))
            yield return step;
        foreach (int step in ProbeBatch.Run(pilots, "both isolated bodies restored and unloaded",
                     pilot => RunBody(pilot.Split(' ')[0], upper), log, fail))
            yield return step;
    }

    private IEnumerable<int> RunHand(string pilot, string[] paths)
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
            log($"P4 {profile.id} PMX listed={assets.Addresses.Has(RigAddresses.Performance)} loaded={profile.art.role?.performance != null}");
            var parts = new Mesh[3];
            for (int i = 0; i < parts.Length; i++)
            {
                var bundle = bundles[i + 1];
                var address = bundle.GetAllAssetNames().Single(a => a.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase));
                parts[i] = RigAssets.Load<GameObject>(bundle, address).GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMesh;
            }
            if (!live)
            {
                foreach (int frame in BodyExercise.Run(profile, assets.Prefab, paths, parts)) yield return frame;
                log($"P4 {profile.id} body motion=0.060m frames=31 host restored");
                yield return 0;
            }
            var shader = CharacterAsset.ResolveDisplay(profile, bundles[0], null, assets);
            log($"P4 {profile.id} renderer validated {shader.name}");
            if (live)
            {
                using (var trial = new LiveOverview(body.gameObject, profile, assets.Prefab, paths, parts))
                using (var portrait = new OverviewPortrait(trial.Current, shader, 0, log))
                {
                    log($"P4 {profile.id} live bones={trial.Matched}/{paths.Length} hidden={trial.Hidden} layer={trial.Current.Skin.gameObject.layer}");
                    long start = Environment.TickCount64;
                    while (Environment.TickCount64 - start < 5000)
                    {
                        trial.Tick();
                        portrait.Tick();
                        if (Environment.TickCount64 - start > 1000 && trial.VisibleFrames == 0)
                            throw new InvalidOperationException("No camera reported the preview visible");
                        yield return 0;
                    }
                    portrait.Tick();
                    log($"P4 {profile.id} live frames={trial.Frames} visible={trial.VisibleFrames} maxRootError={trial.MaxDrift:F7}m Portrait candidates={portrait.Candidates} prepared={portrait.Prepared} post={portrait.Completed} status={portrait.Status}");
                    if (portrait.Completed < 2) throw new InvalidOperationException("Portrait did not reach post-render");
                    if (trial.VisibleFrames < 2) throw new InvalidOperationException("Insufficient visible frames");
                }
                log($"P4 {profile.id} live host restored");
            }
            // Allow deferred Destroy before unloading the model bundle.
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
    }
}
