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
        using (File.Open(marker, FileMode.CreateNew, FileAccess.Write)) { }
        driver = AddComponent<MenuDriver>();
        driver.Session = new MenuCheck(root, s => Log.LogInfo(s), s => Log.LogError(s));
        Log.LogInfo("P4 waiting for active MenuScreen");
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
    private readonly string root;
    private readonly long started = Environment.TickCount64;
    private long next;
    private IEnumerator<int> steps;

    internal MenuCheck(string root, Action<string> log, Action<string> fail)
    {
        this.root = root;
        this.log = log;
        this.fail = fail;
    }

    internal bool Tick()
    {
        try
        {
            if (steps == null)
            {
                long now = Environment.TickCount64;
                if (now < next) return true;
                next = now + 1000;
                if (now - started > 300000) throw new TimeoutException("Menu unavailable");
                if (!Object.FindFirstObjectByType(Il2CppType.Of<EFT.UI.MenuScreen>())) return true;
                log("P4 active MenuScreen, starting isolated checks");
                steps = Run();
            }
            return steps.MoveNext();
        }
        catch (Exception e)
        {
            fail("P4 FAIL " + e);
            return false;
        }
    }

    public void Dispose()
    {
        try { steps?.Dispose(); }
        catch (Exception e) { fail("P4 cleanup " + e); }
        steps = null;
    }

    private IEnumerator<int> Run()
    {
        var pilots = File.ReadAllLines(Path.Combine(root, "pilots.txt"));
        var paths = File.ReadAllLines(Path.Combine(root, "hand.paths"));
        if (pilots.Length != 2 || paths.Length == 0) throw new InvalidDataException("Missing pilot input");
        foreach (string pilot in pilots)
        {
            string[] pair = pilot.Split(' ');
            if (pair.Length != 2 || !RoleDiscovery.RoleKey("characterbridge/" + pair[0] + ".bundle"))
                throw new InvalidDataException("Invalid pilot");
            string id = pair[0];
            AssetBundle pack = null, hands = null;
            try
            {
                if (!Object.FindFirstObjectByType(Il2CppType.Of<EFT.UI.MenuScreen>()))
                    throw new InvalidOperationException("Left menu");
                log("P4 opening " + id);
                var request = AssetBundle.LoadFromFileAsync(Path.Combine(root, id, "model.bundle"));
                while (!request.isDone) yield return 0;
                pack = request.assetBundle;
                if (!pack) throw new InvalidDataException("Missing display bundle");
                request = AssetBundle.LoadFromFileAsync(Path.Combine(root, id, "hands.bundle"));
                while (!request.isDone) yield return 0;
                hands = request.assetBundle;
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
                    log($"P4 {profile.id} {pair[1]} motion={test.Distance:F6}m palm={test.Error:F7}m frames=31");
                }
                finally { Object.Destroy(sample); }
                yield return 0;
            }
            finally
            {
                try { if (hands) hands.Unload(true); }
                finally { if (pack) pack.Unload(true); }
            }
            log("P4 restored and unloaded " + id);
            yield return 0;
        }
        log("P4 PASS both isolated hand rigs");
    }
}
