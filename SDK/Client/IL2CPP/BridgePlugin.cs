using System;
using System.Threading;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Utils;
using UnityEngine;

namespace CharacterBridge;

[BepInPlugin(Id, "Volcano-CharacterBridge", BridgeRelease.Version)]
[BepInDependency("com.sptushonka.custom", "5.0.0")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class BridgePlugin : BasePlugin
{
    public const string Id = "com.volcano.characterbridge";
    private static BridgePlugin owner;
    private ClientSession session;
    internal static WorkshopRuntime Workshop => owner?.session?.Workshop;
    private Action detach;

    public override void Load() => Start(AttachDriver, () => SptContent.Index.Count,
        new RoleDiscovery(message => Log.LogInfo(message)));

    // BepInEx calls Load and Unload on the main thread. Tests replace only the native boundary.
    internal void Start(Func<ClientSession, Action> attach, Func<int> bundleCount, RoleDiscovery discovery = null)
    {
        if (Interlocked.CompareExchange(ref owner, this, null) != null)
            throw new InvalidOperationException("CharacterBridge already has an active session.");

        try
        {
            if (ConfigMigration.CopyIfMissing(Config.ConfigFilePath))
                Config.Reload();

            session = new ClientSession(Config, bundleCount, message => Log.LogInfo(message), End, discovery);
            API.Workshop.Report = message => Log.LogWarning(message);
            detach = attach(session) ?? throw new InvalidOperationException("Missing driver cleanup.");
            Log.LogInfo($"CharacterBridge {BridgeRelease.Version} IL2CPP loaded. P5 workshop preview.");
        }
        catch
        {
            Unload();
            throw;
        }
    }

    private Action AttachDriver(ClientSession client)
    {
        // AddComponent registers the injected type. Awake and OnEnable can run before it returns.
        var driver = AddComponent<BridgeDriver>();
        if (!driver) throw new InvalidOperationException("Could not attach CharacterBridge to Unity.");
        driver.Session = client;
        try { client.AttachWorkshop(Config); }
        catch { driver.Session = null; UnityEngine.Object.Destroy(driver); throw; }
        return () =>
        {
            driver.Session = null;
            if (driver) UnityEngine.Object.Destroy(driver);
        };
    }

    private void End()
    {
        if (!ReferenceEquals(owner, this)) return;
        session = null;
        detach = null;
        try { API.Workshop.Clear(); }
        finally { Interlocked.CompareExchange(ref owner, null, this); }
    }

    public override bool Unload()
    {
        var client = session;
        try { detach?.Invoke(); }
        finally
        {
            if (client != null) client.Dispose();
            else End();
        }
        return true;
    }
}

// A native proxy carries only the callback boundary. Configuration, timers and other
// managed state live in a normal C# object and never require a native object lookup per frame.
public sealed class BridgeDriver : MonoBehaviour
{
    public BridgeDriver(IntPtr pointer) : base(pointer) { }
    internal ClientSession Session;
    private bool restoring;
    private void LateUpdate()
    {
        Session?.Tick();
        // Orbit must survive image effects, including those after onPostRender.
        // Never start or allocate a coroutine without an active camera owner.
        if (restoring || Session?.Workshop?.stage?.Observing != true) return;
        restoring = true;
        try { this.StartCoroutine(RestoreAtFrameEnd()); }
        catch (Exception error)
        {
            restoring = false;
            Session?.Workshop?.stage?.Suspend();
            Session?.Workshop?.Note(error);
        }
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private System.Collections.IEnumerator RestoreAtFrameEnd()
    {
        try
        {
            var wait = new WaitForEndOfFrame();
            while (Session?.Workshop?.stage is { Observing: true } owner)
            {
                yield return wait;
                owner.RestoreOrbit();
            }
        }
        finally { restoring = false; }
    }
    private void OnGUI() => Session?.Draw();
    private void OnApplicationFocus(bool focused) { if (!focused) Session?.Blur(); }
    private void OnDisable() => Session?.Suspend();
    private void OnDestroy()
    {
        var client = Session;
        Session = null;
        client?.Dispose();
    }
}
