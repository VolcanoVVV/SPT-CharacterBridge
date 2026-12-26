using System;
using System.Collections.Generic;
using System.IO;
using CharacterBridge.Diagnostics;
using SPTushonka.Reflection.Patching;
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
    readonly PlayerRoster players;
    bool worldCamera, menusEnabled;
    readonly WorldEnvironment environment;
    Portrait.Vision vision;
    Portrait.Vision? eyeMode, scopeMode;
    bool cameraWarning;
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
            foreach (var role in roles.Values)
                if (role.world?.Actors > 0) return role.label;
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
    private ClientPatches hooks, bodyHooks;
    private bool subscribed, scanning, scanFailed, styleDirty, faulted, notifications;
    private bool reportedCandidateError;
    private bool reportedIconError;
    private readonly HashSet<string> iconReports = new(StringComparer.Ordinal);
    private long nextScan;
    private int terrainMask, lastScan = -1;
    private readonly int mainThread = Environment.CurrentManagedThreadId;
    readonly ThirdPersonInspection inspection;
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
        environment = new WorldEnvironment(log);
        players = new PlayerRoster((skin, changed) => Observe(skin, changed, true), log);
        this.log = log;
        this.rendering = rendering;
        inspection = new ThirdPersonInspection(rendering.InspectionShortcut, () => occlusionMask, log);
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
            log("Portrait native scissor unavailable. Eligible D3D11 views can use shader clipping.");
        PerfectCullingVisibility.Install(log);
        occlusionMask = LayerMask.GetMask("HighPolyCollider","LowPolyCollider","Terrain","Default");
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
        hooks = new ClientPatches(log);
        notifications = Listen<BridgeSkinAppliedPatch>();
        Listen<BridgeIconVersionPatch>();
        Listen<BridgeModelReadyPatch>();
        Listen<BridgeCameraSetupPatch>();
        Listen<BridgeCameraReleasePatch>();
        Camera.onPreRender += submitLenses;
        Listen<BridgeSkinChangedPatch>();
        Listen<BridgeViewChangePatch>();
        Listen<BridgePlayerDeathPatch>();
        Listen<BridgeBodyReleasePatch>();
        Listen<BridgeWorldReleasePatch>();
        log("Portrait cameras active, player roster enabled, skin notifications=" + notifications);
    }

    bool Listen<T>() where T : ModulePatch, new()
    {
        try { hooks.Enable(new T()); return true; }
        catch (Exception e) { log($"Preview notification {typeof(T).Name} unavailable: {e.Message}"); return false; }
    }

    // POV changes can be frequent. Active stages already monitor renderer flags.
    static void ViewChanged(EFT.PlayerBody __instance)
    {
        var current = listener;
        if (current == null || current.mainThread != Environment.CurrentManagedThreadId) return;
        if (__instance && !current.players.Tracked(__instance)) Enqueue(__instance);
    }

    static void BodyChanged(EFT.PlayerBody __instance)
    {
        Enqueue(__instance);
        BodyEnded(__instance);
    }
    static void PlayerEnded()
    {
        var current = listener;
        if (current != null && current.mainThread == Environment.CurrentManagedThreadId)
            current.players.Changed(null);
    }
    static void BodyEnded(EFT.PlayerBody __instance)
    {
        var current = listener;
        if (current != null && current.mainThread == Environment.CurrentManagedThreadId)
        {
            current.rendering.Workshop?.stage?.Invalidate(__instance);
            current.players.Changed(__instance);
        }
    }
    static void WorldEnded(EFT.GameWorld __instance)
    {
        var current = listener;
        if (current != null && current.mainThread == Environment.CurrentManagedThreadId && current.players.IsWorld(__instance))
        {
            try { current.StopSpeech(); current.StopBodies(); current.rendering.Workshop?.ClearHands(); }
            catch (Exception error) { current.log("Player cleanup: " + error); }
            finally { current.players.End(__instance); }
        }
    }
    static void ViewReady(EFT.UI.PlayerModelView __instance)
    {
        Enqueue(__instance);
        var current = listener;
        if (current != null && current.mainThread == Environment.CurrentManagedThreadId)
            current.rendering.Workshop?.stage?.Preview(__instance);
    }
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
    private void Observe(SkinnedMeshRenderer skin, bool rebind, bool world = false)
    {
        try { Consider(skin, rebind, world); }
        catch (Exception error)
        {
            if (!reportedCandidateError) log("Preview renderer discovery: " + error);
            reportedCandidateError = true;
        }
    }

    private void Consider(SkinnedMeshRenderer skin, bool rebind, bool world)
    {
        if (!skin || !skin.gameObject.activeInHierarchy) return;
        var mesh = skin.sharedMesh;
        if (!mesh) return;
        string name = mesh.name;
        int split = name.LastIndexOf('_');
        if (split is < 2 or > 30 ||
            !(name.EndsWith("_head", StringComparison.Ordinal) || name.EndsWith("_top", StringComparison.Ordinal) ||
              name.EndsWith("_bottom", StringComparison.Ordinal) ||
              world && name.EndsWith("_hands", StringComparison.Ordinal))) return;
        string id = name[..split], key = CharacterAsset.Key(id);
        if (!discovery.TryVerified(key, out var stamp)) return;
        if (!world && (!menusEnabled || players.Owns(skin) || skin.GetComponentInParent<EFT.Player>(true))) return;
        if (!roles.TryGetValue(key, out var role) || role.file != stamp ||
            (role.id != null && !string.Equals(role.id, id, StringComparison.Ordinal)))
        {
            if (!RoleDiscovery.StillCurrent(key, stamp)) return;
            if (role != null)
            {
                roles.Remove(key);
                try { role.Dispose(); }
                catch (Exception error) { log("Preview stale release: " + error.Message); }
            }
            roles.Add(key, role = new Role(this, key, id, stamp));
        }
        if (role.file == stamp && (role.id == null || role.id == id)) role.Observe(skin, rebind, world);
    }

    private void Drain()
    {
        if (!menusEnabled) assembling.Clear();
        if (assembling.Count != 0)
        {
            foreach (var root in assembling)
            {
                if (!root || !root.gameObject.activeInHierarchy || root.GetComponentInParent<EFT.Player>(true)) continue;
                foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) pending.Add(skin);
            }
            assembling.Clear();
        }
        DrainSkins();
    }

    // Skin.Apply can replace only the wrist/fingers, retaining the same
    // PlayerBody, slot, renderer, mesh and pelvis. Resolve ownership after
    // roster refresh and never send an equipped skin through menu discovery.
    private void DrainSkins()
    {
        try
        {
            for (int i = 0; i < pending.Count; ++i)
            {
                var skin = pending[i];
                if (!skin) continue;
                bool equipped = players.Owns(skin);
                if (equipped || menusEnabled) Observe(skin, true, equipped);
            }
        }
        finally { pending.Clear(); }
    }

    private void Discover(Camera camera)
    {
        Drain();
        // In a live world the roster and native view notifications already
        // cover the relevant hierarchies. Never scan the raid for UI models.
        if (players.InWorld) return;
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

    private bool OwnsPreview(Camera camera, SkinnedMeshRenderer driver)
    {
        // A compositing camera sees the finished image. The camera attached
        // to the model view defines the viewing direction in model space.
        var view = images.TryGetValue(camera, out var image) && image ? FindView(image) : null;
        if (!view) view = FindView(camera);
        return !view || view == FindView(driver);
    }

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

    bool performanceLighting;
    bool PlayerCamera(Camera camera, out bool primary)
    {
        primary = false;
        vision = Portrait.Vision.Visible;
        if (!players.InWorld || camera.cameraType != CameraType.Game) return false;
        bool scope = false;
        try
        {
            var manager = EFT.CameraControl.CameraManager.Instance;
            var main = manager?.Camera;
            primary = main ? camera == main : camera.name == "FPS Camera";
            var optic = primary ? null : manager?.OpticCameraManager;
            scope = !primary && optic != null && camera == optic.Camera;
            if (!primary && !scope) return false;
            if (rendering.FollowSensors)
            {
                var effect = primary ? manager?.EffectsController : null;
                var heat = scope ? optic.ThermalVision : effect?.ThermalVision;
                var night = scope ? optic.NightVision : effect?.NightVision;
                vision = SceneWeather.Mode(rendering.FollowSensors, heat?.On == true, night?.On == true);
            }
            ref var previous = ref (primary ? ref eyeMode : ref scopeMode);
            if (previous != vision)
            {
                previous = vision;
                log($"Player camera {camera.name} scope={scope} sensor={vision}");
            }
        }
        catch (Exception error)
        {
            if (!cameraWarning) log("Player camera unavailable: " + error.Message);
            cameraWarning = true;
        }
        return primary || scope;
    }

    private void Before(Camera camera)
    {
        if (!subscribed || scanning || !camera) return;
        scanning = true;
        try
        {
            worldCamera = PlayerCamera(camera, out bool primary);
            var provider = rendering.Workshop?.stage;
            // Replacement roles are rendered by CharacterBridge in every
            // primary world camera. Keep the studio fallback active in raids
            // as well as in the hideout when TOD or native probes are absent.
            performanceLighting = primary && worldCamera && vision == Portrait.Vision.Visible && players.World;
            if (provider != null)
            {
                provider.RememberView(camera);
                provider.Background(camera, null);
                if (primary) provider.OrbitCamera(camera);
                else if (!worldCamera && provider.Active && camera.targetTexture)
                    provider.Observe(camera, FindView(camera), 2);
            }
            if (primary && provider?.Observing != true && rendering.Body == ViewMode && !liftFailed)
                try { RenderLift(camera); }
                catch (Exception error) { liftFailed = true; RestoreLift(); log("View offset skipped: " + error.Message); }
            if (worldCamera && pending.Count != 0) DrainSkins();
            if (camera.cameraType == CameraType.Game || camera.cameraType == CameraType.Preview)
            {
                if (menusEnabled && !worldCamera) Discover(camera);
            }
            rendering.Workshop?.BeforeCamera(camera, vision);
            inspection.Stage(camera);
            var workshop = rendering.Workshop;
            long started = workshop?.ObserveFrames == true ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            var comparison = workshop?.Comparison;
            batch.LocalComposite = workshop?.UseLocal ?? rendering.Local;
            batch.Transient = (comparison?.UsePool(rendering.Transient) ?? rendering.Transient) && (worldCamera || !diagnostic);
            batch.Partition = comparison?.UsePartition(rendering.Partition) ?? rendering.Partition;
            batch.ShadowOverride = comparison?.ShadowOverride;
            bool shared = !rendering.SharingFailed && (workshop?.UsePortrait2 ?? rendering.Shared);
            pass.Run(roles, camera, shared ? batch : null, fallback);
            // A verified host can appear before its asynchronous bundle has
            // finished loading. Hide only those pending hosts for this camera
            // pass. Role.After restores the original visibility after the
            // native camera has rendered, including on a failed request.
            foreach (var role in roles.Values) role.GuardPending(camera);
            rendering.Workshop?.CommitShading(camera);
            if (started != 0) workshop.ObserveCamera(this, camera, started);
        }
        catch (Exception error) { log("Preview discovery failed: " + error); }
        finally { scanning = false; }
    }

    private void After(Camera camera)
    {
        if (!subscribed || !camera) return;
        rendering.Workshop?.stage?.AfterCamera(camera);
        if (liftedCamera == camera) RestoreLift();
        RestoreLenses(camera);
        rendering.Workshop?.AfterCamera(camera);
        inspection.After(camera);
        foreach (var role in roles.Values)
        {
            try { role.After(camera); }
            catch (Exception error) { role.Fault(camera, error); }
        }
    }

    internal void Tick(bool enabled)
    {
        if (menusEnabled != enabled)
        {
            if (subscribed) Dispose();
            menusEnabled = enabled;
            faulted = false;
        }
        if (!discovery.HasVerified && rendering.Workshop?.stage == null)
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
        inspection.Tick();
        inspection.Prepare();
        RestoreLenses();
        RestoreLift();
        players.Tick();
        Drain();
        if (rendering.Workshop?.Opened == true) DiscoverControls();
        styleDirty = rendering.Refresh();
        environment.Refresh(players.World, rendering);
        if (!players.InWorld) eyeMode = scopeMode = null;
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

    internal void StopSpeech()
    {
        foreach (var role in roles.Values) role.StopSpeech();
    }

    internal void Suspend() => Dispose();

    public void Dispose()
    {
        inspection.Restore();
        PerfectCullingVisibility.Dispose();
        if (listener == this) listener = null;
        if (subscribed)
        {
            subscribed = false;
            try { Camera.onPreCull -= before; } catch (Exception e) { log(e.Message); }
            try { Camera.onPostRender -= after; } catch (Exception e) { log(e.Message); }
            try { Camera.onPreRender -= submitLenses; } catch (Exception e) { log(e.Message); }
            bodyHooks?.Dispose();
            bodyHooks = null;
            hooks?.Dispose();
            notifications = false;
            hooks = null;
        }
        DisposeLenses();
        StopBodies();
        attempted = centerReady = blockedNetwork = liftFailed = resetWarning = false;
        clearance = null;
        environment.Reset();
        eyeMode = scopeMode = null;
        players.Clear();
        cameraWarning = worldCamera = false;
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
        private readonly Dictionary<SkinnedMeshRenderer, bool> pendingGuard = new();
        private readonly RoleReadiness readiness = new();
        private AssetBundleCreateRequest request;
        private AssetBundle bundle;
        private PortraitRoleSettings settings;
        WorkshopRuntime.CharacterModel model;
        internal PreviewStage stage;
        internal PreviewStage world;
        internal void StopSpeech() => world?.StopSpeech();
        internal PreviewStage Current => owner.worldCamera ? world : stage;
        private Profile profile;
        private RigAssets assets;
        private Material[] templates;
        private Shader shader;
        private int reportedActors = -1;
        private int reportedHosts = -1;
        internal IEnumerable<(Rig rig, SecondaryMotion secondary)> Snapshots()
        {
            if (stage != null) foreach (var actor in stage.Snapshots()) yield return actor;
            if (world != null) foreach (var actor in world.Snapshots()) yield return actor;
        }
        private Exception failure;
        private long lastUse = Environment.TickCount64;
        int reportedHands = -1;
        private bool failed;
        private readonly long loadStarted = Environment.TickCount64;
        private const long LoadTimeoutMs = 15000;

        internal Role(OverviewRuntime owner, string key, string id, RoleDiscovery.FileStamp file)
        {
            this.owner = owner;
            this.key = key;
            this.id = id;
            this.file = file;
            request = AssetBundle.LoadFromFileAsync(file.Path) ?? throw new IOException("Cannot load " + key);
        }

        internal void Observe(SkinnedMeshRenderer skin, bool rebind, bool player)
        {
            if (failed) return;
            if (settings == null) waiting.Add(skin);
            else GetStage(player).Observe(skin, rebind);
        }

        internal void GuardPending(Camera camera)
        {
            if (!readiness.BlocksNative || waiting.Count == 0 || !camera) return;
            foreach (var skin in waiting)
            {
                if (!skin || !skin.enabled || !skin.gameObject.activeInHierarchy) continue;
                bool player = owner.players.Owns(skin);
                bool validCamera = player
                    ? owner.worldCamera && camera.cameraType == CameraType.Game
                    : !owner.worldCamera && camera.targetTexture &&
                      (camera.cameraType == CameraType.Game || camera.cameraType == CameraType.Preview);
                if (!validCamera || (camera.cullingMask & (1 << skin.gameObject.layer)) == 0 ||
                    skin.forceRenderingOff) continue;
                pendingGuard[skin] = false;
                skin.forceRenderingOff = true;
            }
        }

        private void RestorePending()
        {
            foreach (var pair in pendingGuard)
                if (pair.Key && pair.Key.forceRenderingOff) pair.Key.forceRenderingOff = pair.Value;
            pendingGuard.Clear();
        }

        private void Bind()
        {
            bundle = request.assetBundle;
            request = null;
            if (!bundle || !RoleDiscovery.StillCurrent(key, file)) throw new InvalidDataException("Stale preview " + key);
            profile = CharacterAsset.ReadDisplay(bundle, key, out assets);
            if (CharacterAsset.Key(profile.id) != key) throw new InvalidDataException("Mismatched role key");
            id ??= profile.id;
            label = profile.art.role?.label ?? id;
            OverviewDemand.Validate(id, profile);
            // ResolveDisplay validates the material contract, binds PMX and
            // computes EyeLayout. A catalog-only load still needs all three.
            owner.resources.LoadEyes(owner.log);
            shader = CharacterAsset.ResolveDisplay(profile, bundle, owner.resources.Renderer(assets.Addresses), assets);
            owner.rendering.Workshop?.CompatibilityRecord(key, profile.package, null);
            readiness.MarkBound();
            if (waiting.Count == 0)
            {
                owner.rendering.BindRole(profile, null, assets.Avatar.sharedMesh);
                owner.inspected[key] = file;
                return;
            }
            model = owner.rendering.Workshop?.RegisterActions(profile, bundle, assets);
            templates = assets.Avatar.sharedMaterials;
            owner.Activate();
            settings = owner.rendering.BindRole(profile, templates, assets.Avatar.sharedMesh);
            owner.inspected[key] = file;
            foreach (var skin in waiting)
            {
                if (!skin) continue;
                bool player = owner.players.Owns(skin);
                if (!player && (!owner.menusEnabled || skin.GetComponentInParent<EFT.Player>(true))) continue;
                GetStage(player).Observe(skin);
            }
            waiting.Clear();
        }

        // One bundle lease, separate mutable camera buffers, bindings and poses.
        private PreviewStage GetStage(bool player)
        {
            var existing = player ? world : stage;
            if (existing != null) return existing;
            var next = new PreviewStage(profile, bundle, assets, templates, shader, file.Crc, settings.Eyes,
                owner.rendering.Gaze, player ? owner.players.Ready : owner.AllowRig, settings.ApplyMotion, owner.Report,
                player ? owner.players.Owns : null);
            next.ActionModel = model;
                if (!player) next.OwnsView = owner.OwnsPreview;
            next.Workshop = owner.rendering.Workshop;
            try
            {
                if (player)
                {
                    next.SpeechConfig = owner.rendering;
                    next.Weather = owner.environment.Weather;
                    next.PlayerOwner = owner.players.Actor;
                    next.CanResize = owner.CanResize;
                    next.UpdateBody = owner.TickBody;
                    next.ReleaseBody = owner.RemoveBody;
                    next.LocalFirstPerson = owner.players.LocalFirstPerson;
                    next.LateWorldPose = skin => {
                        var local = owner.players.Actor(skin);
                        return local && local.IsYourPlayer && local.PointOfView == EFT.EPointOfView.ThirdPerson &&
                            owner.rendering.Workshop?.stage?.Showing(local) != true;
                    };
                    next.PrimaryView = static camera => camera == EFT.CameraControl.CameraManager.Instance?.Camera;
                    next.BindHands(owner.rendering.Workshop?.Hands(id));
                }
                if (player) next.Trace = owner.log;
                if (!player && owner.diagnostic)
                {
                    next.Trace = owner.Report;
                    next.AcquireSample = owner.AcquireSample;
                }
                next.Resize(settings.Size);
                if (owner.rendering.Workshop is { } workshop)
                {
                    var effect = next.Effect;
                    next.Controls = workshop.Hands(id);
                    next.Markers = workshop.DrawContacts;
                    if (player)
                    {
                        try
                        {
                            var palette = GearPass.Look.From(templates);
                            next.HandGear = (camera, arm) => workshop.ShadeHands(camera, arm.Skin,
                                owner.players.Actor(arm.Skin), effect, palette);
                        }
                        catch (Exception error) { owner.log("Hand gear palette unavailable: " + error.Message); }
                    }
                    next.SamplePreviewAtCull = !player;
                    next.Fit = rig => workshop.Fit(rig, effect, templates, player ? owner.players.Actor(rig.Drivers[0]) : null);
                }
                Apply(next);
                if (player) world = next;
                else stage = next;
                readiness.MarkReady();
                owner.log((player ? "Portrait player ready " : "Portrait preview ready ") + key);
                return next;
            }
            catch { next.Dispose(); throw; }
        }

        private void Apply(PreviewStage target)
        {
            if (target == null) return;
            owner.rendering.Style.Apply(target.Effect);
            settings.Apply(target.Effect);
            target.ArmStrength = owner.rendering.ArmStrength;
            target.Contacts = owner.rendering.Contacts;
            target.TerrainMask = owner.rendering.TerrainFeet ? owner.terrainMask : 0;
            target.Retune();
        }

        public bool Collect(Camera camera)
        {
            if (failed || failure != null) return false;
            if (settings == null)
            {
                if (owner.worldCamera || !camera.targetTexture || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.Preview)) return false;
                // A one-shot icon has no second callback. Only finish a cold
                // request here if this camera can actually see a waiting part.
                bool candidate = false;
                foreach (var skin in waiting)
                    if (skin && skin.enabled && skin.gameObject.activeInHierarchy && !skin.forceRenderingOff &&
                        (camera.cullingMask & (1 << skin.gameObject.layer)) != 0) { candidate = true; break; }
                if (!candidate) return false;
                Bind();
            }
            var other = owner.worldCamera ? stage : world;
            if (other != null && other.Effect.HasCapture(camera)) other.Effect.Detach(camera);
            long start = FrameTrace.Start();
            bool accepted = Current?.Collect(camera) == true;
            if (FrameTrace.Current is { } trace) trace.Work.Collect += FrameTrace.Since(start);
            return accepted;
        }

        public bool Draw(Camera camera, Portrait.Batch group)
        {
            long start = FrameTrace.Start();
            if (Current.World) Current.PerformanceLighting(owner.performanceLighting);
            bool result = Current.Draw(camera, group, owner.vision);
            if (FrameTrace.Current is { } trace) trace.Work.Draw += FrameTrace.Since(start);
            return result;
        }
        public void Detach(Camera camera) => Current.Effect.Detach(camera);
        public void Finish(Camera camera)
        {
            long start = FrameTrace.Start();
            Current.Finish(camera);
            if (FrameTrace.Current is { } trace) trace.Work.Finish += FrameTrace.Since(start);
        }

        internal void After(Camera camera)
        {
            stage?.After(camera);
            world?.After(camera);
            RestorePending();
        }

        public void Fault(Camera camera, Exception error)
        {
            failure ??= error;
            try { stage?.Effect.Detach(camera); world?.Effect.Detach(camera); } catch (Exception cleanup) { owner.log(cleanup.Message); }
        }

        internal bool Tick()
        {
            if (failed) return Environment.TickCount64 - lastUse < 10000;
            try
            {
                if (failure != null) throw new InvalidOperationException("Camera callback", failure);
                if (settings == null)
                {
                    if (!request.isDone)
                    {
                        if (Environment.TickCount64 - loadStarted > LoadTimeoutMs)
                            throw new TimeoutException("Role bundle load timed out: " + key);
                        return true;
                    }
                    waiting.RemoveWhere(static s => !s || !s.gameObject.activeInHierarchy);
                    if (waiting.Count == 0 && id != null) return false;
                    Bind();
                    if (settings == null) return false;
                }
                stage?.Restore();
                world?.Restore();
                var workshop = owner.rendering.Workshop;
                bool editing = workshop?.Editing(label) == true;
                if (editing != settings.Editing || owner.styleDirty)
                {
                    settings.Editing = editing;
                    Apply(stage);
                    Apply(world);
                }
                if (stage != null) settings.Sync(stage.Effect);
                if (world != null) settings.Sync(world.Effect);
                if (workshop?.Dragging != true)
                {
                    stage?.Resize(settings.Size);
                    world?.Resize(settings.Size);
                }
                stage?.Tick(Time.unscaledDeltaTime);
                if (world != null)
                {
                    world.Probe = owner.environment.Water;
                    long start = FrameTrace.Start();
                    world.Tick(Time.deltaTime);
                    if (FrameTrace.Current is { } trace) trace.Work.World += FrameTrace.Since(start);
                }
                if (world != null && (reportedActors != world.Actors || reportedHosts != world.Hosts || reportedHands != world.Hands))
                {
                    reportedActors = world.Actors;
                    reportedHosts = world.Hosts;
                    reportedHands = world.Hands;
                    owner.log($"Player bindings {label} hosts={reportedHosts} rigs={reportedActors} hands={reportedHands}");
                }
                if (world?.Hosts == 0)
                {
                    world.Dispose();
                    world = null;
                    owner.log("Portrait player released " + key);
                }
                if (stage?.Hosts > 0 || world != null) lastUse = Environment.TickCount64;
                return Environment.TickCount64 - lastUse < 5000;
            }
            catch (Exception error)
            {
                failed = true;
                readiness.MarkFailed();
                lastUse = Environment.TickCount64;
                owner.rendering.Workshop?.CompatibilityRecord(key, null, error.Message);
                owner.Report("Skipped preview " + key + ": " + error);
                Dispose();
                return true;
            }
        }

        public void Dispose()
        {
            RestorePending();
            if (!failed) readiness.Retire();
            var previous = stage;
            stage = null;
            waiting.Clear();
            var gameplay = world;
            world = null;
            try { try { previous?.Dispose(); } finally { gameplay?.Dispose(); } }
            finally
            {
                owner.rendering.Workshop?.ReleaseActions(model);
                model = null;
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
