using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CharacterBridge;

// Listen before the first preview is drawn. A player icon can be rendered
// once and cached without ever constructing an OverallScreen or PlayerModelView.
internal sealed partial class OverviewRuntime : IDisposable
{
    readonly Portrait.Batch batch = new();
    readonly PortraitPass pass = new();
    readonly Action<Exception> fallback;

    void DisableSharing(Exception error)
    {
        rendering.SharingFailed = true;
        rendering.Workshop?.CancelBenchmark("共享合成失败");
        log("Portrait shared draw failed, retrying independent targets in the same camera pass: " + error);
    }
    private static OverviewRuntime listener;
    private readonly RoleDiscovery discovery;
    internal string FocusRole
    {
        get
        {
            foreach (var role in roles.Values)
                if (role.stage?.Actors > 0) return role.label;
            return null;
        }
    }
    private readonly Action<string> log;
    private readonly PortraitConfiguration rendering;
    private readonly PortraitResources resources = new();
    private readonly Dictionary<string, Role> roles = new(StringComparer.Ordinal);
    internal Dictionary<string, Role>.ValueCollection ActiveRoles => roles.Values;
    private readonly List<string> expired = new();
    private readonly HashSet<Camera> cameras = new();
    private readonly List<SkinnedMeshRenderer> pending = new();
    private readonly HashSet<Component> assembling = new();
    private readonly Camera.CameraCallback before, after;
    private Harmony hooks;
    private bool subscribed, scanning, scanFailed, styleDirty, faulted, notifications;
    private bool reportedCandidateError;
    private bool reportedIconError;
    private readonly HashSet<string> iconReports = new(StringComparer.Ordinal);
    private long nextScan;
    private int terrainMask, lastScan = -1;
    private readonly int mainThread = Environment.CurrentManagedThreadId;
    private int captures;
    private readonly bool diagnostic;

    // A local troubleshooting session only. The sentinel expires even if
    // the user leaves the plugin folder untouched between launches.
    private void Report(string message)
    {
        log(message);
        if (diagnostic) Debug.Log(message);
    }

    private bool AcquireSample()
    {
        if (captures <= 0) return false;
        --captures;
        return true;
    }

    internal OverviewRuntime(RoleDiscovery discovery, Action<string> log, PortraitConfiguration rendering)
    {
        this.discovery = discovery;
        fallback = DisableSharing;
        this.log = log;
        this.rendering = rendering;
        string marker = Path.Combine(Path.GetDirectoryName(typeof(OverviewRuntime).Assembly.Location) ?? "", "PortraitTrace.enabled");
        if (File.Exists(marker))
        {
            var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(marker);
            diagnostic = age >= TimeSpan.Zero && age < TimeSpan.FromHours(2);
            if (diagnostic) { captures = 24; log("Portrait diagnostics active for up to 24 captures"); }
        }
        before = new Action<Camera>(Before);
        after = new Action<Camera>(After);
        submitLenses = new Action<Camera>(SubmitLenses);
    }

    private void Start()
    {
        if (!PortraitPlatform.Scissor)
            log("Portrait scissor unavailable in this player. Using full-target composite, sharing unchanged.");
        terrainMask = LayerMask.GetMask("HighPolyCollider", "Terrain", "LowPolyCollider", "Default", "StaticObject");
        subscribed = true;
        try
        {
            Camera.onPreCull += before;
            Camera.onPostRender += after;
            listener = this;
        }
        catch { Dispose(); throw; }
        // A pooled camera may render several icons in one frame. Collect only
        // the renderer here. Do not load assets or mutate the assembling skin.
        try
        {
            hooks = new Harmony("com.volcano.characterbridge.preview.skin");
            var method = AccessTools.DeclaredMethod(typeof(Diz.Skinning.Skin), "ApplySkin", Type.EmptyTypes)
                ?? throw new MissingMethodException("Skin.ApplySkin");
            hooks.Patch(method, postfix: new HarmonyMethod(typeof(OverviewRuntime), nameof(Applied)));
            notifications = true;
        }
        catch (Exception error) { log("Preview using camera discovery only: " + error.Message); }
        try
        {
            var method = AccessTools.DeclaredMethod(typeof(PlayerIconRequest), "GetHashSum", Type.EmptyTypes)
                ?? throw new MissingMethodException("PlayerIconRequest.GetHashSum");
            hooks.Patch(method, postfix: new HarmonyMethod(typeof(OverviewRuntime), nameof(VersionIcon)));
        }
        catch (Exception error) { log("Preview icon cache unchanged: " + error.Message); }
        HookAssembly(typeof(EFT.UI.PlayerModelView), "OnLoadingCompleted", nameof(ViewReady));
        HookAssembly(typeof(EFT.UI.CameraImage), "SetupPreCull", nameof(LensCamera));
        HookAssembly(typeof(EFT.UI.CameraImage), "CleanUp", nameof(ReleaseCamera));
        Camera.onPreRender += submitLenses;
        HookAssembly(typeof(EFT.PlayerBody), "SetSkin", nameof(BodyChanged));
        HookAssembly(typeof(EFT.PlayerBody), "UpdatePlayerRenders", nameof(BodyChanged));
        log("Portrait preview cameras active, skin notifications=" + notifications);
    }

    void HookAssembly(Type type, string name, string callback)
    {
        try
        {
            var method = AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.Name, name);
            hooks.Patch(method, postfix: new HarmonyMethod(typeof(OverviewRuntime), callback));
        }
        catch (Exception e) { log($"Preview notification {name} unavailable: {e.Message}"); }
    }

    static void BodyChanged(EFT.PlayerBody __instance) => Enqueue(__instance);
    static void ViewReady(EFT.UI.PlayerModelView __instance) => Enqueue(__instance);
    static void Enqueue(Component component)
    {
        var current = listener;
        if (current != null && current.mainThread == Environment.CurrentManagedThreadId && component)
            current.assembling.Add(component);
    }

    // Never edit or invalidate the game's memory/disk caches. A miss for the
    // versioned request uses the normal icon renderer and our camera callback.
    private static void VersionIcon(PlayerIconRequest __instance, ref int __result)
    {
        var current = listener;
        if (current == null || current.mainThread != Environment.CurrentManagedThreadId) return;
        try
        {
            var parts = __instance.customization;
            if (parts == null || !parts.TryGetValue(EFT.EBodyModelPart.Head, out var head)) return;
            var solver = Comfort.Common.Singleton<EFT.CustomizationSolver>.Instance;
            var key = PreviewIconKey.Role(solver?.GetBundle(head)?.path);
            if (key == null || !current.discovery.TryVerified(key, out var file)) return;
            __result = PreviewIconKey.Version(__result, file.Crc);
            if (current.iconReports.Add(key))
                current.log($"Portrait icon {key} cache key={__result}");
        }
        catch (Exception error)
        {
            if (!current.reportedIconError) current.log("Preview icon request: " + error.Message);
            current.reportedIconError = true;
        }
    }

    private static void Applied(Diz.Skinning.Skin __instance)
    {
        var current = listener;
        if (current == null || current.mainThread != Environment.CurrentManagedThreadId) return;
        try
        {
            if (__instance && __instance.SkinnedMeshRenderer is { } skin && skin)
                current.pending.Add(skin);
        }
        catch (Exception error) { current.log("Preview skin notification: " + error.Message); }
    }

    // Discovery does not depend on a screen name or a required torso.
    private void Observe(SkinnedMeshRenderer skin, bool rebind)
    {
        try { Consider(skin, rebind); }
        catch (Exception error)
        {
            if (!reportedCandidateError) log("Preview renderer discovery: " + error);
            reportedCandidateError = true;
        }
    }

    private void Consider(SkinnedMeshRenderer skin, bool rebind)
    {
        if (!skin || !skin.gameObject.activeInHierarchy) return;
        var mesh = skin.sharedMesh;
        if (!mesh) return;
        string name = mesh.name;
        int split = name.LastIndexOf('_');
        if (split is < 2 or > 30 ||
            !(name.EndsWith("_head", StringComparison.Ordinal) || name.EndsWith("_top", StringComparison.Ordinal) ||
              name.EndsWith("_bottom", StringComparison.Ordinal))) return;
        string id = name[..split], key = CharacterAsset.Key(id);
        if (!discovery.TryVerified(key, out var stamp) || skin.GetComponentInParent<EFT.Player>(true)) return;
        if (!roles.TryGetValue(key, out var role))
        {
            if (!RoleDiscovery.StillCurrent(key, stamp)) return;
            roles.Add(key, role = new Role(this, key, id, stamp));
        }
        if (role.file == stamp && (role.id == null || role.id == id)) role.Observe(skin, rebind);
    }

    private void Drain()
    {
        if (assembling.Count != 0)
        {
            foreach (var root in assembling)
            {
                if (!root || !root.gameObject.activeInHierarchy || root.GetComponentInParent<EFT.Player>(true)) continue;
                foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) pending.Add(skin);
            }
            assembling.Clear();
        }
        try
        {
            for (int i = 0; i < pending.Count; ++i) Observe(pending[i], true);
        }
        finally { pending.Clear(); }
    }

    private void Discover(Camera camera)
    {
        Drain();
        bool first = cameras.Add(camera);
        long now = Environment.TickCount64;
        if (scanFailed || (!first && now < nextScan) || lastScan == Time.frameCount) return;
        lastScan = Time.frameCount;
        // Recover missing notifications, without traversing the scene on
        // every camera pass, or once per role. Recheck pooled UI on re-entry.
        nextScan = now + (notifications ? 5000 : 1000);
        cameras.RemoveWhere(static c => !c);
        try
        {
            // A cold camera can point at an existing model, without applying
            // any skin since the previous frame. Never scan once per actor.
            var active = Object.FindObjectsByType(Il2CppType.Of<SkinnedMeshRenderer>(),
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var item in active) Observe(item.Cast<SkinnedMeshRenderer>(), false);
        }
        catch (Exception error)
        {
            scanFailed = true;
            log("Preview fallback scan unavailable: " + error);
        }
    }

    private EFT.UI.PlayerModelView FindView(Component source) =>
        rendering.Workshop is { } workshop ? workshop.Previews.FindView(source) :
            source.GetComponentInParent<EFT.UI.PlayerModelView>(true);

    private bool? AllowRig(SkinnedMeshRenderer skin)
    {
        // PlayerIconCreatorModelView also has MenuPlayerPoser, a PlayerBody
        // and sometimes a complete outfit. Only a loaded PlayerModelView can
        // grant ownership of its drivers. Camera compositing needs no grant.
        var view = FindView(skin);
        if (!view) return false;
        if (!view.LoadingComplete) return null;
        return view.PlayerBody && skin.transform.IsChildOf(view.PlayerBody.transform);
    }

    private void Before(Camera camera)
    {
        if (!subscribed || scanning || !camera) return;
        scanning = true;
        try
        {
            if (camera.targetTexture && (camera.cameraType == CameraType.Game || camera.cameraType == CameraType.Preview))
                Discover(camera);
            rendering.Workshop?.BeforeCamera(camera);
            var workshop = rendering.Workshop;
            long started = workshop?.ObserveFrames == true ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            batch.LocalComposite = workshop?.UseLocal ?? rendering.Local;
            bool shared = !rendering.SharingFailed && (workshop?.UsePortrait2 ?? rendering.Shared);
            pass.Run(roles, camera, shared ? batch : null, fallback);
            rendering.Workshop?.CommitShading(camera);
            if (started != 0) workshop.ObserveCamera(this, camera, started);
        }
        catch (Exception error) { log("Preview discovery failed: " + error); }
        finally { scanning = false; }
    }

    private void After(Camera camera)
    {
        if (!subscribed || !camera) return;
        RestoreLenses(camera);
        rendering.Workshop?.AfterCamera(camera);
        foreach (var role in roles.Values)
        {
            try { role.stage?.After(camera); }
            catch (Exception error) { role.Fault(camera, error); }
        }
    }

    internal void Tick(bool enabled)
    {
        if (!enabled || !discovery.HasVerified)
        {
            if (subscribed) Dispose();
            faulted = false;
            return;
        }
        if (faulted) return;
        try { Update(); }
        catch (Exception error)
        {
            faulted = true;
            log("Preview cameras disabled until reset: " + error);
            Dispose();
        }
    }

    private void Update()
    {
        if (!subscribed) Start();
        RestoreLenses();
        Drain();
        if (rendering.Workshop?.Opened == true) DiscoverControls();
        styleDirty = rendering.Refresh();
        if (styleDirty && resources.Active) rendering.Style.Apply(resources.Contour, terrainMask);
        foreach (var pair in roles)
        {
            var role = pair.Value;
            try
            {
                if (discovery.TryVerified(pair.Key, out var file) && role.file == file && role.Tick()) continue;
            }
            catch (Exception error) { log("Preview update " + pair.Key + ": " + error); }
            expired.Add(pair.Key);
        }
        foreach (var key in expired)
        {
            roles.Remove(key, out var role);
            try { role.Dispose(); } catch (Exception error) { log("Preview release: " + error); }
        }
        expired.Clear();
    }

    // Serialize cold catalog loads. The existing camera path can claim that
    // same request if a user selects the outfit while it is loading.
    private readonly Dictionary<string, RoleDiscovery.FileStamp> inspected = new(StringComparer.Ordinal);
    private void DiscoverControls()
    {
        foreach (var role in roles.Values) if (role.id == null) return;
        var entries = discovery.Entries();
        while (entries.MoveNext())
        {
            var (key, row) = entries.Current;
            if (!row.Ready || roles.ContainsKey(key) ||
                (inspected.TryGetValue(key, out var prior) && prior == row.File)) continue;
            inspected[key] = row.File;
            try
            {
                if (RoleDiscovery.StillCurrent(key, row.File))
                    roles.Add(key, new Role(this, key, null, row.File));
            }
            catch (Exception error) { log("Workshop catalog " + key + ": " + error.Message); }
            return;
        }
    }

    private void Activate()
    {
        if (resources.Active) return;
        resources.Activate();
        rendering.Style.Apply(resources.Contour, terrainMask);
        log("Portrait Unity 6 EdgeResolve and SceneReceiver ready");
    }

    internal void Suspend() => Dispose();

    public void Dispose()
    {
        if (listener == this) listener = null;
        if (subscribed)
        {
            subscribed = false;
            try { Camera.onPreCull -= before; } catch (Exception e) { log(e.Message); }
            try { Camera.onPostRender -= after; } catch (Exception e) { log(e.Message); }
            try { Camera.onPreRender -= submitLenses; } catch (Exception e) { log(e.Message); }
            try { hooks?.UnpatchSelf(); } catch (Exception e) { log(e.Message); }
            hooks = null;
        }
        DisposeLenses();
        batch.Reset();
        rendering.SharingFailed = false;
        foreach (var role in roles.Values)
            try { role.Dispose(); } catch (Exception e) { log("Preview release: " + e); }
        roles.Clear();
        assembling.Clear();
        pending.Clear();
        cameras.Clear();
        iconReports.Clear();
        expired.Clear();
        nextScan = 0;
        lastScan = -1;
        scanFailed = notifications = reportedCandidateError = reportedIconError = false;
        resources.Release();
    }

    internal sealed class Role : IDisposable, IPortraitTarget
    {
        private readonly OverviewRuntime owner;
        private readonly string key;
        internal string id;
        internal string label;
        internal readonly RoleDiscovery.FileStamp file;
        private readonly HashSet<SkinnedMeshRenderer> waiting = new();
        private AssetBundleCreateRequest request;
        private AssetBundle bundle;
        private PortraitRoleSettings settings;
        internal PreviewStage stage;
        private Exception failure;
        private long lastUse = Environment.TickCount64;
        private bool failed;

        internal Role(OverviewRuntime owner, string key, string id, RoleDiscovery.FileStamp file)
        {
            this.owner = owner;
            this.key = key;
            this.id = id;
            this.file = file;
            request = AssetBundle.LoadFromFileAsync(file.Path) ?? throw new IOException("Cannot load " + key);
        }

        internal void Observe(SkinnedMeshRenderer skin, bool rebind)
        {
            if (failed) return;
            if (stage == null) waiting.Add(skin);
            else stage.Observe(skin, rebind);
        }

        private void Bind()
        {
            bundle = request.assetBundle;
            request = null;
            if (!bundle || !RoleDiscovery.StillCurrent(key, file)) throw new InvalidDataException("Stale preview " + key);
            var profile = CharacterAsset.ReadDisplay(bundle, key, out var assets);
            if (CharacterAsset.Key(profile.id) != key) throw new InvalidDataException("Mismatched role key");
            id ??= profile.id;
            label = profile.art.role?.label ?? id;
            OverviewDemand.Validate(id, profile);
            // ResolveDisplay validates the material contract, binds PMX and
            // computes EyeLayout. A catalog-only load still needs all three.
            owner.resources.LoadEyes(owner.log);
            var shader = CharacterAsset.ResolveDisplay(profile, bundle, owner.resources.Renderer(assets.Addresses), assets);
            owner.rendering.Workshop?.CompatibilityRecord(key, profile.package, null);
            if (waiting.Count == 0)
            {
                owner.rendering.BindRole(profile, null, assets.Avatar.sharedMesh);
                owner.inspected[key] = file;
                return;
            }
            Material[] templates = assets.Avatar.sharedMaterials;
            owner.Activate();
            settings = owner.rendering.BindRole(profile, templates, assets.Avatar.sharedMesh);
            owner.inspected[key] = file;
            stage = new PreviewStage(profile, bundle, assets, templates, shader, file.Crc, settings.Eyes,
                owner.rendering.Gaze, owner.AllowRig, settings.ApplyMotion, owner.Report);
            if (owner.diagnostic)
            {
                stage.Trace = owner.Report;
                stage.AcquireSample = owner.AcquireSample;
            }
            stage.Resize(settings.Size);
            if (owner.rendering.Workshop is { } workshop)
            {
                var effect = stage.Effect;
                stage.Fit = rig => workshop.Fit(rig, effect, templates);
            }
            Apply();
            foreach (var skin in waiting) stage.Observe(skin);
            waiting.Clear();
            owner.log("Portrait preview ready " + key);
        }

        private void Apply()
        {
            owner.rendering.Style.Apply(stage.Effect);
            settings.Apply(stage.Effect);
            stage.Retune();
        }

        public bool Collect(Camera camera)
        {
            if (failed || failure != null) return false;
            if (stage == null)
            {
                if (!camera.targetTexture || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.Preview)) return false;
                // A one-shot icon has no second callback. Only finish a cold
                // request here if this camera can actually see a waiting part.
                bool candidate = false;
                foreach (var skin in waiting)
                    if (skin && skin.enabled && skin.gameObject.activeInHierarchy && !skin.forceRenderingOff &&
                        (camera.cullingMask & (1 << skin.gameObject.layer)) != 0) { candidate = true; break; }
                if (!candidate) return false;
                Bind();
            }
            return stage.Collect(camera);
        }

        public bool Draw(Camera camera, Portrait.Batch group) => stage.Draw(camera, group);
        public void Detach(Camera camera) => stage.Effect.Detach(camera);
        public void Finish(Camera camera) => stage.Finish(camera);

        public void Fault(Camera camera, Exception error)
        {
            failure ??= error;
            try { stage?.Effect.Detach(camera); } catch (Exception cleanup) { owner.log(cleanup.Message); }
        }

        internal bool Tick()
        {
            if (failed) return Environment.TickCount64 - lastUse < 10000;
            try
            {
                if (failure != null) throw new InvalidOperationException("Camera callback", failure);
                if (stage == null)
                {
                    if (!request.isDone) return true;
                    waiting.RemoveWhere(static s => !s || !s.gameObject.activeInHierarchy);
                    if (waiting.Count == 0 && id != null) return false;
                    Bind();
                    if (stage == null) return false;
                }
                stage.Restore();
                var workshop = owner.rendering.Workshop;
                bool editing = workshop?.Editing(label) == true;
                if (editing != settings.Editing || owner.styleDirty)
                {
                    settings.Editing = editing;
                    Apply();
                }
                if (workshop?.Dragging != true) stage.Resize(settings.Size);
                stage.Tick(Time.unscaledDeltaTime);
                if (stage.Hosts != 0) lastUse = Environment.TickCount64;
                return Environment.TickCount64 - lastUse < 5000;
            }
            catch (Exception error)
            {
                failed = true;
                lastUse = Environment.TickCount64;
                owner.rendering.Workshop?.CompatibilityRecord(key, null, error.Message);
                owner.Report("Skipped preview " + key + ": " + error);
                Dispose();
                return true;
            }
        }

        public void Dispose()
        {
            var previous = stage;
            stage = null;
            waiting.Clear();
            try { previous?.Dispose(); }
            finally
            {
                var pending = request;
                request = null;
                var owned = bundle;
                bundle = null;
                if (pending != null) owned = pending.assetBundle;
                if (owned) owned.Unload(true);
            }
        }
    }
}
