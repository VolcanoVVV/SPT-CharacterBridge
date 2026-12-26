using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// One role can occur in multiple menus, pooled icons and character views at
// once. The individual host surfaces and assembled rigs use one compositor.
// A newly completed preview may need its first pose between LateUpdate and culling.
internal sealed class PreviewStage : IDisposable {
    internal interface IEquipment : IDisposable {
        void Pose(float delta);
        void Restore();
        void Before(Camera camera);
        void After(Camera camera);
    }
    internal Func<Rig, IEquipment> Fit;
#if CB_IL2CPP
    internal PortraitConfiguration SpeechConfig;
    internal WorkshopRuntime Workshop;
    internal WorkshopRuntime.CharacterModel ActionModel;
    internal Func<SkinnedMeshRenderer, EFT.Player> PlayerOwner;
#endif
    sealed class Host {
        internal SkinnedMeshRenderer skin;
        internal Mesh mesh;
        internal Transform root;
        internal bool first, hand, dirty = true, tracked, rejected, enabled, active;
        internal PreviewHostTint tint;
        internal void Release() {
            var owned = tint;
            tint = null;
            owned?.Dispose();
        }
    }

    sealed class Actor : IDisposable {
#if CB_IL2CPP
        internal PlayerSpeech speech;
        internal Vector3 earlyWrist;
        internal bool sampledWrist;
#endif
        internal IEquipment equipment;
        internal Camera fittedCamera;
        internal bool posed, pending, waitForWorldCamera, weatherFailed, firstPersonRoute;
        internal float sampled, nextProbe;
        internal OverviewMotion motion;
        internal OverviewOptics optics;
        internal OverviewGaze gaze;
        internal bool reportedTurn, reportedMouth;
        internal FacePose.Channel mouth;
        bool deferredRestore;
        internal void BeginFrame(bool deferPose) {
            fittedCamera = null;
            equipment?.Restore();
            // Unity can skin between LateUpdate and onPreCull. Keep the last
            // complete display pose until this actor can actually be sampled.
            deferredRestore = deferPose && posed;
            if (!deferredRestore) RestorePose();
        }
        internal void BeforePose() {
            if (deferredRestore) RestorePose();
        }
        void RestorePose() {
            deferredRestore = false;
#if CB_IL2CPP
            speech?.Restore();
#endif
            gaze.Restore();
            optics.Restore();
            motion.Restore();
        }
        public void Dispose() {
#if CB_IL2CPP
            speech?.Stop();
#endif
            try { try { equipment?.Dispose(); } finally { gaze?.Dispose(); } }
            finally {
                try { optics?.Dispose(); }
                finally { motion?.Dispose(); }
            }
        }
    }

    readonly Profile profile;
    Mesh prepared;
    bool preparedOnce;
    readonly AssetBundle pack;
    readonly RigAssets assets;
    readonly Material[] templates;
    readonly EyeSettings eyes;
    readonly GazeSettings gaze;
    readonly Action<OverviewMotion> tune;
    readonly Action<string> log;
    // null is a real, still assembling player view. false is a standalone
    // surface (including account cards) which must remain visible.
    readonly Func<SkinnedMeshRenderer, bool?> allowFull;
    readonly Func<SkinnedMeshRenderer, bool> equipped;
    internal bool World => equipped != null;
    internal Action<Rig> UpdateBody, ReleaseBody;
    internal Func<Rig, float, bool> CanResize;
    internal Func<SkinnedMeshRenderer, bool> LocalFirstPerson;
    internal Func<SkinnedMeshRenderer, bool> LateWorldPose;
    internal Func<Camera,bool> PrimaryView;
    internal float ArmStrength = 1;
    internal MotionContacts.Quality Contacts = MotionContacts.Quality.High;
    internal int TerrainMask;
    internal SceneWeather Weather;
    internal WaterContact.Sample Probe;
    SceneWeather.Response response;
    readonly List<SkinnedMeshRenderer> sleeves = new List<SkinnedMeshRenderer>();
    HandBindings hands;
    internal int Hands => hands?.Count ?? 0;
    internal Action<Camera, ArmSkin> HandGear;
    internal Action<Camera, Rig.ContactSample, Rig.ContactSample> Markers;
    internal HandValues Controls;
    int handRetry;
    bool pendingHands;
    internal void BindHands(HandValues controls) {
        if (!World || hands != null || string.IsNullOrEmpty(profile.firstPerson)) return;
        hands = new HandBindings(profile, assets.Avatar, controls,
            e => log?.Invoke("Hand binding " + profile.id + ": " + e)) {
            Log = log, MeshChanged = ChangedMesh
        };
    }

    void ChangedMesh(SkinnedMeshRenderer skin) {
        if (!index.TryGetValue(skin, out var host)) return;
        host.mesh = skin.sharedMesh;
        if (host.tracked) Effect.UpdateInstanceMesh(skin);
    }

    bool IsHand(Mesh mesh) => hands != null && mesh.name == profile.firstPerson;
    readonly List<Host> assembling = new List<Host>();
    readonly List<SkinnedMeshRenderer> guarded = new List<SkinnedMeshRenderer>();
    Camera guardCamera;
    readonly BodyBindings bodies;
    readonly Dictionary<Rig, Actor> actors = new Dictionary<Rig, Actor>();
    readonly Dictionary<SkinnedMeshRenderer, Host> index = new Dictionary<SkinnedMeshRenderer, Host>();
    readonly List<Host> hosts = new List<Host>();
    readonly List<SkinnedMeshRenderer> visible = new List<SkinnedMeshRenderer>();
    readonly Action<Rig> pose, firstPose;
    internal bool SamplePreviewAtCull;
    bool pendingPose;
    int poseMask;
    readonly HashSet<Camera> cameras = new HashSet<Camera>();
    readonly HashSet<Camera> finished = new HashSet<Camera>();
    readonly List<Camera> stale = new List<Camera>();
    bool dirty, disposed, incomplete;
    int retry;
    float delta;
    internal readonly Portrait Effect;
    internal int Hosts { get; private set; }
    internal int Actors => actors.Count;
    internal Action<string> Trace;
    internal Func<bool> AcquireSample;
    readonly HashSet<Camera> rejected = new HashSet<Camera>();
    internal IEnumerable<(Rig rig, SecondaryMotion secondary)> Snapshots()
    {
        foreach (var pair in actors) yield return (pair.Key, pair.Value.motion?.Secondary);
    }

    internal PreviewStage(Profile profile, AssetBundle pack, RigAssets assets, Material[] templates,
                          Shader shader, uint crc, EyeSettings eyes, GazeSettings gaze,
                          Func<SkinnedMeshRenderer, bool?> allowFull, Action<OverviewMotion> tune, Action<string> log,
                          Func<SkinnedMeshRenderer, bool> equipped = null) {
        this.equipped = equipped;
        this.profile = profile;
        this.pack = pack;
        this.assets = assets;
        this.templates = templates;
        this.eyes = eyes;
        this.gaze = gaze;
        this.log = log;
        this.tune = tune;
        this.allowFull = allowFull;
        pose = TickPose;
        firstPose = FirstPose;
        bodies = new BodyBindings(profile, assets.Prefab, Bind, e => log?.Invoke("Preview rig " + profile.id + ": " + e), Release);
        bodies.RetainHidden = equipped;
        Effect = new Portrait(profile, shader);
        try {
            Effect.SetCompositeContract(crc);
            Effect.Configure(profile.art.gain, 1f);
        } catch { Dispose(); throw; }
    }

    internal void Observe(SkinnedMeshRenderer skin, bool rebind = false) {
        if (disposed || !skin) return;
        if (index.TryGetValue(skin, out var known)) {
            known.dirty |= rebind;
            return;
        }
        var mesh = skin.sharedMesh;
        if (!mesh || (!IsHand(mesh) && Array.IndexOf(profile.selectors, mesh.name) < 0)) return;
        var host = new Host { skin = skin };
        hosts.Add(host);
        index.Add(skin, host);
        dirty = true;
    }

    void RefreshHosts() {
        Hosts = 0;
        for (int i = hosts.Count - 1; i >= 0; --i) {
            var entry = hosts[i];
            var skin = entry.skin;
            var mesh = skin ? skin.sharedMesh : null;
            if (!mesh || (World && !equipped(skin)) ||
                (mesh != entry.mesh && !IsHand(mesh) && Array.IndexOf(profile.selectors, mesh.name) < 0)) {
                entry.Release();
                Effect.Untrack(skin);
                index.Remove(skin);
                hosts.RemoveAt(i);
                dirty = true;
                continue;
            }
            bool active = skin.gameObject.activeInHierarchy;
            bool first = active && entry.hand && LocalFirstPerson?.Invoke(skin) == true;
            if (entry.first != first) {
                entry.first = first;
                if (!first) { Effect.Untrack(skin); entry.tracked = entry.rejected = false; }
                dirty = true;
            }
            if (entry.active != active) {
                entry.active = active;
                entry.dirty = dirty = true;
                if (!active) { entry.Release(); Effect.Untrack(skin); }
            }
            if (!active) continue;
            Hosts++;
            var root = skin.rootBone;
            if (entry.enabled != skin.enabled) { entry.enabled = skin.enabled; dirty = true; }
            if (entry.dirty || entry.mesh != mesh || entry.root != root) {
                entry.Release();
                Effect.Untrack(skin);
                entry.hand = IsHand(mesh);
                entry.first = entry.hand && LocalFirstPerson?.Invoke(skin) == true;
                entry.mesh = mesh;
                entry.root = root;
                entry.dirty = entry.tracked = entry.rejected = false;
                dirty = true;
            }
        }
    }

    void TrackVisible() {
        foreach (var entry in hosts) {
            if (!entry.active || entry.tracked || entry.rejected || (entry.hand && !entry.first)) continue;
            var skin = entry.skin;
            if (!skin.enabled || skin.forceRenderingOff) continue;
            try {
                // The host supplies geometry/depth. _Region selects a slot on
                // the verified avatar, including for a head with no torso.
                Effect.Track(skin, templates);
                Effect.SetPreview(skin, !World);
                if (!World) entry.tint = PreviewHostTint.Attach(skin);
                entry.tracked = true;
            } catch (Exception error) {
                Effect.Untrack(skin);
                entry.rejected = true;
                log?.Invoke("Skipped preview surface " + entry.mesh.name + ": " + error.Message);
            }
        }
    }

    void PrepareMesh(Rig rig) {
        if (!preparedOnce) {
            preparedOnce = true;
            var source = rig.Skin.sharedMesh;
            void Adopt(Mesh next) {
                if (!next || next == source) return;
                if (prepared && prepared != next) OutfitGeometry.Free(prepared);
                prepared = next;
            }
            try { Adopt(RoleModule.Find(profile.id)?.PrepareMesh(source)); }
            catch (Exception e) { log?.Invoke("Role mesh: " + e.Message); }
            try { Adopt(UpperContactProfile.Prepare(profile, rig.Skin, prepared ? prepared : source)); }
            catch (Exception e) { log?.Invoke("Upper contact mesh: " + e.Message); }
            try { Adopt(SleeveRoom.Prepare(profile, rig.Skin, prepared ? prepared : source)); }
            catch (Exception e) { log?.Invoke("Sleeve mesh: " + e.Message); }
            try { Adopt(ResponseMesh.Prepare(profile, rig.Skin, prepared ? prepared : source, prepared)); }
            catch (Exception e) { log?.Invoke("Response mesh: " + e.Message); }
        }
        if (prepared) rig.Skin.sharedMesh = prepared;
    }

    void Bind(Rig rig) {
        rig.SetPreview(!World);
        // The UI and its driver skeleton can outlive the scene that was
        // active when the unparented display model was instantiated. Only
        // retain our own clone. BodyBindings still disposes it with its drivers.
        if (!World && Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(rig.Model);
        PrepareMesh(rig);
        var actor = new Actor();
        actors.Add(rig, actor);
#if CB_IL2CPP
        actor.motion = new OverviewMotion(rig, pack, assets, Environment.TickCount, ActionModel?.clips);
        if (ActionModel != null && Workshop?.stage != null)
            actor.motion.Layer = Workshop.BindPose(rig, actor.motion.Presentation, ActionModel, PlayerOwner?.Invoke(rig.Drivers[0]));
#else
        actor.motion = new OverviewMotion(rig, pack, assets, Environment.TickCount);
#endif
        Effect.Track(rig.Skin, null);
        Effect.SetPreview(rig.Skin, !World);
        actor.motion.Attach(Effect);
        tune?.Invoke(actor.motion);
        actor.mouth = actor.motion.Presentation.Face?.channels.Find(static channel => channel.key == "open");
        actor.optics = new OverviewOptics(rig, Effect, eyes, log, actor.motion.Performance);
#if CB_IL2CPP
        actor.optics.PlayerOwner = PlayerOwner;
        actor.motion.PlayerOwner = PlayerOwner;
        if (World && SpeechConfig != null) {
            try { actor.speech = new PlayerSpeech(SpeechConfig, rig, log); }
            catch (Exception error) { log?.Invoke("Speech setup skipped: " + error.Message); }
        }
#endif
        actor.gaze = new OverviewGaze(rig, gaze, log);
        actor.equipment = Fit?.Invoke(rig);
        log?.Invoke($"Preview rig {profile.id} eyes={actor.optics.Active} film={EyeDriver.Filter != null} lids={actor.optics.Lids} pmx={actor.motion.Performance != null} secondary={actor.motion.Secondary?.Count ?? 0}");
    }

    void Release(Rig rig) {
        if (!actors.TryGetValue(rig, out var actor)) return;
        actors.Remove(rig);
        try { try { ReleaseBody?.Invoke(rig); } finally { actor.Dispose(); } }
        finally { Effect.Untrack(rig.Skin); }
    }

    void TickPose(Rig rig) {
        var actor = actors[rig];
        if (actor.waitForWorldCamera) {
#if CB_IL2CPP
            actor.sampledWrist = Diagnostics.FrameTrace.Current != null && rig.TryWristSample(out actor.earlyWrist);
#endif
            actor.pending = pendingPose = true;
            return;
        }
        actor.pending = false;
        Pose(rig);
    }
    void Pose(Rig rig) {
#if CB_IL2CPP
        var trace = World ? Diagnostics.FrameTrace.Current : null;
        long poseStart = trace != null ? Diagnostics.FrameTrace.Start() : 0;
#endif
        var actor = actors[rig];
        actor.BeforePose();
        if (World) {
            UpdateBody?.Invoke(rig);
            rig.SyncVisibility();
            bool firstPerson = LocalFirstPerson?.Invoke(rig.Drivers[0]) == true;
#if CB_IL2CPP
            if (trace != null) {
                trace.Work.Hands |= firstPerson;
                trace.Work.Body |= !firstPerson;
            }
#endif
            var lower = rig.UpdateLower(firstPerson);
            if (lower) ChangedMesh(lower);
            if (actor.firstPersonRoute != firstPerson) {
                actor.firstPersonRoute = firstPerson;
                log?.Invoke($"Dual skeleton {profile.id} view={(firstPerson ? "FirstPerson" : "External")} hands={Hands} lower={(lower ? "adapted" : "native-or-hidden")}");
            }
            if (!rig.Showing) {
#if CB_IL2CPP
                actor.speech?.Stop();
#endif
                rig.ClearContacts();
                if (actor.posed) actor.equipment?.Pose(0);
                actor.posed = false;
#if CB_IL2CPP
                if (trace != null) trace.Work.Pose += Diagnostics.FrameTrace.Since(poseStart);
#endif
                return;
            }
        }
        actor.motion.PrepareDetail(delta);
#if CB_IL2CPP
        long fitStart = trace != null ? Diagnostics.FrameTrace.Start() : 0;
#endif
        if (actor.equipment == null) rig.UpdatePose();
        else actor.equipment.Pose(delta);
#if CB_IL2CPP
        if (trace != null) trace.Work.Fit += Diagnostics.FrameTrace.Since(fitStart);
#endif
        actor.motion.TerrainMask = TerrainMask;
        actor.motion.Tick(delta, actor.optics, actor.gaze);
#if CB_IL2CPP
        long speechStart = trace != null ? Diagnostics.FrameTrace.Start() : 0;
        if (actor.motion.Far) actor.speech?.Stop();
        else actor.speech?.Step(PlayerOwner?.Invoke(rig.Drivers[0]), delta);
        if (trace != null) trace.Work.Speech += Diagnostics.FrameTrace.Since(speechStart);
#endif
        if (World && Weather != null && !actor.weatherFailed) {
#if CB_IL2CPP
            long weatherStart = trace != null ? Diagnostics.FrameTrace.Start() : 0;
#endif
            try { EnvironmentStep(rig, actor); }
            catch (Exception error) {
                actor.weatherFailed = true;
                log?.Invoke("Actor weather disabled: " + error);
            }
#if CB_IL2CPP
            if (trace != null) trace.Work.Weather += Diagnostics.FrameTrace.Since(weatherStart);
#endif
        }
        actor.posed = true;
#if CB_IL2CPP
        if (trace != null) trace.Work.Pose += Diagnostics.FrameTrace.Since(poseStart);
#endif
    }

    void EnvironmentStep(Rig rig, Actor actor) {
        bool moving = Weather.Movement && !actor.motion.Far;
        var position = rig.Anchor.position;
        float yaw = rig.BodyHeading ?? rig.Anchor.eulerAngles.y;
        bool distant = actor.motion.Far;
#if CB_IL2CPP
        var player = PlayerOwner?.Invoke(rig.Drivers[0]);
        if (player) {
            moving &= player.IsYourPlayer || rig.Skin.isVisible;
            yaw = rig.BodyHeading ?? player.Rotation.x;
            if (moving) position = player.Position;
            distant |= !player.IsYourPlayer && !rig.Skin.isVisible;
        }
#endif
        Effect.RainMotion(rig.Skin, position, yaw, Weather.Drift, moving);
        float now = Time.time;
        if (Probe == null || now < actor.nextProbe) return;
        actor.nextProbe = now + (distant ? .3f : .08f);
        var contact = Effect.Soles(rig.Skin);
        if (contact == null || !contact.Ready) return;
        contact.Update(Probe, (now - actor.sampled) / Mathf.Max(.25f, profile.art.drySeconds));
        actor.sampled = now;
        Effect.Contact(rig.Skin, contact.left, contact.right);
    }

    internal void Restore() {
        RestoreAssembly();
        bool deferred = !World && SamplePreviewAtCull;
        foreach (var pair in actors) {
            var actor = pair.Value;
            // The local in-raid body can finish its native IK batch after
            // BridgeDriver.LateUpdate. Sample once at the gameplay camera.
            actor.waitForWorldCamera = World && actor.posed && pair.Key.Drivers[0] &&
                LateWorldPose?.Invoke(pair.Key.Drivers[0]) == true;
            actor.BeginFrame(deferred || actor.waitForWorldCamera);
            if (!deferred || !actor.posed || log == null || (actor.reportedTurn && actor.reportedMouth)) continue;
            // One sample per feature and actor, after the old eager-restore
            // point. A sample inside Collect alone can hide a neutral frame.
            var rig = pair.Key;
            if (!rig.Skin || !rig.Showing) continue;
            if (!actor.reportedTurn && actor.gaze.Held && actor.gaze.Turn > .1f) {
                actor.reportedTurn = true;
                log($"Portrait retained gaze {profile.id} turn={actor.gaze.Turn:F2}");
            }
            if (!actor.reportedMouth && actor.mouth is { value: > .01f } channel &&
                rig.Skin.sharedMesh && (uint)channel.shape < (uint)rig.Skin.sharedMesh.blendShapeCount) {
                actor.reportedMouth = true;
                log($"Portrait retained mouth {profile.id} input={channel.value:F3} weight={rig.Skin.GetBlendShapeWeight(channel.shape):F2} pmx={channel.morph >= 0}");
            }
        }
    }

    void RestoreAssembly() {
        foreach (var skin in guarded) if (skin) skin.forceRenderingOff = false;
        guarded.Clear();
        guardCamera = null;
    }

    void GuardAssembly(Camera camera) {
        foreach (var entry in assembling) {
            var skin = entry.skin;
            if (!skin || !skin.enabled || skin.forceRenderingOff ||
                (camera.cullingMask & (1 << skin.gameObject.layer)) == 0) continue;
            guardCamera = camera;
            guarded.Add(skin);
            skin.forceRenderingOff = true;
        }
    }

#if CB_IL2CPP
    internal void StopSpeech() {
        foreach (var actor in actors.Values) actor.speech?.Stop();
    }
#endif
    internal void Retune() {
        foreach (var actor in actors.Values) tune?.Invoke(actor.motion);
    }

    internal void Resize(float size) {
        size = BodySize.Normalize(size);
        if (bodies.Size == size) return;
        if (CanResize != null)
            foreach (var rig in actors.Keys)
                if (!CanResize(rig, size)) return;
        bodies.Size = size;
        dirty = true;
    }

    bool Reconcile(bool tick) {
        // Losing just the display clone does not change a single host flag.
        // Revalidate ownership before the first draw, even after LateUpdate.
        // No hierarchy search or per-frame allocation on an intact preview.
        if (!World && !dirty) {
            for (int i = 0; i < bodies.Count; ++i) {
                var rig = bodies[i];
                if (rig.Model && rig.Skin) continue;
                dirty = true;
                log?.Invoke($"Preview rig {profile.id} display lost, checking live drivers");
                break;
            }
        }
        if (!dirty) {
            foreach (var pending in assembling)
                if (allowFull(pending.skin).HasValue) { dirty = true; break; }
        }
        if (hands != null && (dirty || (tick && pendingHands && --handRetry <= 0))) {
            sleeves.Clear();
            foreach (var h in hosts)
                if (h.active && h.hand && h.enabled && h.first) sleeves.Add(h.skin);
            hands.Reconcile(sleeves);
            pendingHands = hands.Count < sleeves.Count;
            handRetry = 8;
            sleeves.Clear();
            if (!tick) UpdateHands(null);
        }
        if (dirty || (tick && incomplete && --retry <= 0)) {
            dirty = false;
            retry = 60;
            visible.Clear();
            assembling.Clear();
            foreach (var h in hosts) {
                if (!h.active || h.hand) continue;
                var ready = allowFull(h.skin);
                if (!ready.HasValue) assembling.Add(h);
                else if (ready.Value) visible.Add(h.skin);
            }
            try {
                bodies.Reconcile(visible);
                incomplete = visible.Count >= profile.selectors.Length && bodies.Count * profile.selectors.Length != visible.Count;
            }
            finally { visible.Clear(); }
            return true;
        }
        return false;
    }

    void FirstPose(Rig rig) {
        var actor = actors[rig];
        if (!actor.pending && actor.posed) return;
        if (actor.waitForWorldCamera && !primaryPass) {
            actor.pending = pendingPose = true;
            return;
        }
        // An earlier thumbnail/depth camera may not render this actor.
        // Do not consume another layer's only animation sample for this frame.
        if (!World && SamplePreviewAtCull && (poseMask & (1 << rig.Drivers[0].gameObject.layer)) == 0) {
            actor.pending = pendingPose = true;
            return;
        }
#if CB_IL2CPP
        if (actor.waitForWorldCamera && actor.sampledWrist && Diagnostics.FrameTrace.Current is { } trace &&
            rig.TryWristSample(out var finalWrist)) {
            trace.Work.WristSamples++;
            trace.Work.WristDelta = Math.Max(trace.Work.WristDelta, Vector3.Distance(actor.earlyWrist, finalWrist) * 1000);
        }
        actor.sampledWrist = false;
#endif
        actor.waitForWorldCamera = actor.pending = false;
        Pose(rig);
    }

    bool primaryPass;
    internal void Tick(float dt) {
        if (disposed) return;
        RestoreAssembly();
        delta = CharacterDetail.PresentationDelta(!World, dt);
        RefreshHosts();
        Reconcile(true);
        UpdateHands(null);
        int count = bodies.Count;
        // MenuPlayerPoser finishes its IK in LateUpdate, potentially after
        // BridgeDriver. Consume that final sample once, before the first draw.
        pendingPose = !World && SamplePreviewAtCull && count > 0;
        if (pendingPose) {
            foreach (var actor in actors.Values) actor.pending = true;
        } else bodies.Update(pose);
        if (bodies.Count != count) dirty = true;
        if (World && Weather != null && response.Step(Weather, profile.art, Effect.ReceivesWeather, out float rain))
            Effect.Weather(-1, response.Wet, rain);
        Effect.Tick();
        foreach (var camera in cameras)
            if (!camera || !Effect.HasCapture(camera)) stale.Add(camera);
        foreach (var camera in stale) { cameras.Remove(camera); finished.Remove(camera); }
        if (rejected.Count != 0) rejected.RemoveWhere(static cam => !cam);
        stale.Clear();
    }

    void UpdateHands(Camera camera) {
        if (Hands == 0) return;
        int count = hands.Count;
#if CB_IL2CPP
        long start = Diagnostics.FrameTrace.Start();
#endif
        hands.Update(ArmStrength, Contacts, camera);
#if CB_IL2CPP
        if (World && Diagnostics.FrameTrace.Current is { } trace) {
            trace.Work.Hands |= hands.Count > 0;
            trace.Work.HandsTime += Diagnostics.FrameTrace.Since(start);
        }
#endif
        if (count != hands.Count) dirty = true;
    }

    internal bool Prepare(Camera camera, Portrait.Batch batch = null) {
        if (!Collect(camera) || !Draw(camera, batch)) return false;
        Finish(camera);
        return true;
    }

    internal bool Collect(Camera camera) {
        if (disposed || !camera) return false;
        if (World ? camera.cameraType != CameraType.Game :
            !camera.targetTexture || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.Preview)) {
            if (Effect.HasCapture(camera)) Effect.Detach(camera);
            return false;
        }
        RestoreAssembly();
        RefreshHosts();
        bool changed = Reconcile(false);
        if ((pendingPose || changed) && bodies.Count != 0) {
            if (delta <= 0) delta = CharacterDetail.PresentationDelta(!World, Time.unscaledDeltaTime);
            poseMask = camera.cullingMask;
            primaryPass = !World || PrimaryView == null || PrimaryView(camera);
            pendingPose = false;
            int count = bodies.Count;
            bodies.Update(firstPose);
            // A driver can be invalidated during a pose callback. Keep the
            // retry scheduled even if no skin notification follows.
            if (bodies.Count != count) { incomplete = true; retry = 8; }
        }
        if (Hosts == 0) {
            if (Effect.HasCapture(camera)) Effect.Detach(camera);
            return false;
        }
        UpdateHands(camera);
        // Only the view drawing this display can supply its next lens.
#if CB_IL2CPP
        long gazeStart = Diagnostics.FrameTrace.Start();
#endif
        ObserveGaze(camera);
#if CB_IL2CPP
        if (World && Diagnostics.FrameTrace.Current is { } trace)
            trace.Work.Gaze += Diagnostics.FrameTrace.Since(gazeStart);
#endif
        GuardAssembly(camera);
        TrackVisible();
        return true;
    }

    internal Func<Camera, SkinnedMeshRenderer, bool> OwnsView;
    void ObserveGaze(Camera camera) {
        foreach (var pair in actors) {
            var rig = pair.Key;
            if (pair.Value.pending || !rig.Showing || !rig.Skin ||
                (camera.cullingMask & (1 << rig.Skin.gameObject.layer)) == 0) continue;
            if (OwnsView != null && !OwnsView(camera, rig.Drivers[0])) continue;
            pair.Value.gaze.Observed(camera);
        }
    }

#if CB_IL2CPP
    internal void PerformanceLighting(bool active) {
        if (!active && !litPerformance) return;
        bool lit = false;
        foreach (var pair in actors) {
            var actor = pair.Value.motion.Layer?.actor;
            // The world stage is built from the local PlayerBody and can be
            // created before OverviewMotion has attached its actor wrapper.
            // Requiring that wrapper made the first-person surfaces fall back
            // to scene lighting for a few frames, and indoor scenes could stay
            // black. World-stage surfaces are already scoped to the local body.
            bool show = active && (World || actor && actor.IsYourPlayer &&
                Workshop?.stage?.Showing(actor) == true);
            Effect.SetPerformanceLight(pair.Key.Skin, show);
            lit |= show;
        }
        if (lit != litPerformance) Trace?.Invoke($"World performance light {profile.id} active={active} studio={lit}");
        litPerformance = lit;
    }
    bool litPerformance;
#endif

    internal bool Draw(Camera camera, Portrait.Batch batch, Portrait.Vision mode = Portrait.Vision.Visible) {
        SkinnedMeshRenderer dancer = null;
#if CB_IL2CPP
        if (World && Workshop?.stage?.Observing == true && PrimaryView?.Invoke(camera) == true) {
            foreach (var pair in actors) {
                var actor = pair.Value.motion.Layer?.actor;
                if (actor && actor.IsYourPlayer && Workshop.stage.Showing(actor)) {
                    dancer = pair.Key.Skin;
                    break;
                }
            }
        }
#endif
        bool accepted = World ? Effect.PreparePlayer(camera, batch, mode, dancer)
                              : Effect.PrepareOverview(camera, batch);
        if (!accepted) {
            if (Trace != null && rejected.Count < 16 && !rejected.Contains(camera)) {
                foreach (var entry in hosts) {
                    if (!entry.active || (camera.cullingMask & (1 << entry.skin.gameObject.layer)) == 0) continue;
                    rejected.Add(camera);
                    var target = camera.targetTexture;
                    string layout = target ? $"{target.descriptor.dimension}/{target.descriptor.volumeDepth}/{target.descriptor.vrUsage}" : "screen";
                    Trace($"Portrait rejected {profile.id} camera={camera.name} reason={Effect.Status} target={layout} eye={camera.stereoActiveEye} rect={camera.rect} pixels={camera.pixelRect} screen={Screen.width}x{Screen.height} mask={camera.cullingMask:X8} hosts={Hosts} rigs={Actors} assembling={assembling.Count} tracked={entry.tracked} hidden={entry.skin.forceRenderingOff}");
                    break;
                }
            }
            return false;
        }
        if (Trace != null) rejected.Remove(camera);
        return true;
    }

    internal void Finish(Camera camera) {
        if (HandGear != null && hands?.Visible(camera) is { } arm) HandGear(camera, arm);
        foreach (var pair in actors) {
            var rig = pair.Key;
            if (rig.Showing && rig.Skin && (camera.cullingMask & (1 << rig.Skin.gameObject.layer)) != 0)
            {
#if CB_IL2CPP
                var layer = pair.Value.motion.Layer;
                if (World) pair.Value.speech?.BeforeRender();
                if (layer != null && rig.Preview)
                    layer.target.ObservePrepared(camera, rig.Skin, rig.RootTarget + Vector3.up * .55f, rig.RootTarget, 4);
#endif
                var actor = pair.Value;
                if (actor.equipment != null) {
                    if (actor.fittedCamera) actor.equipment.Restore();
                    actor.fittedCamera = camera;
                    actor.equipment.Before(camera);
                }
            }
        }
        if (cameras.Add(camera)) {
            var rt = camera.targetTexture;
            string target = rt ? $"{rt.width}x{rt.height}" : "backbuffer";
            log?.Invoke($"Portrait prepared {profile.id} camera={camera.name} path={camera.actualRenderingPath} size={camera.pixelWidth}x{camera.pixelHeight} target={target} samples={Effect.LastSamples} draws={Effect.LastDraws} hosts={Effect.LastHosts} rigs={actors.Count} mode={Effect.Status} world={World} rect={camera.rect} pixels={camera.pixelRect}");
        }
    }

    internal void After(Camera camera) {
        if (disposed || !camera) return;
        if (guardCamera == camera) RestoreAssembly();
        foreach (var actor in actors.Values) {
            if (actor.fittedCamera != camera) continue;
            actor.fittedCamera = null;
            actor.equipment.After(camera);
        }
        if (Markers != null && Controls != null && Controls["debug"] >= .5f && cameras.Contains(camera) && Effect.HasView(camera)) {
            if (hands?.Visible(camera)?.Driver is FirstPersonHands.Binding binding)
                Markers(camera, binding.Markers(0), binding.Markers(1));
            foreach (var rig in actors.Keys) {
                if (!rig.Showing || !rig.Skin || (camera.cullingMask & (1 << rig.Skin.gameObject.layer)) == 0) continue;
#if CB_IL2CPP
                if (World && PlayerOwner?.Invoke(rig.Drivers[0])?.IsYourPlayer != true) continue;
#endif
                Markers(camera, rig.LeftContact, rig.RightContact);
            }
        }
        if (finished.Contains(camera) || !cameras.Contains(camera)) return;
        if (!Effect.ReadWork(camera, out var bytes, out var pixels) || pixels <= 0) return;
        finished.Add(camera);
        log?.Invoke($"Portrait post-render {profile.id} camera={camera.name} pixels={pixels} bufferBytes={bytes} resolve={Effect.ResolveFor(camera)}");
        if (!World && Trace != null && (AcquireSample == null || AcquireSample())) Inspect(camera);
    }

    // Opt-in only. Read a small copy of our isolated color attachment, never
    // the player's screen. Missing IL2CPP readback calls must not disable a role.
    void Inspect(Camera camera) {
        try {
            var source = Effect.PreviewCapture(camera);
            if (!source) return;
            var result = Sample(source);
            Trace($"Portrait capture {profile.id} camera={camera.name} target={source.width}x{source.height} covered={result.covered}/4096 lit={result.lit} peak={result.peak} hosts={Effect.LastHosts} rigs={Actors} repairs={Effect.Repairs}");
        } catch (Exception error) {
            Trace($"Portrait sample unavailable {profile.id} camera={camera.name}: {error.Message}");
            Trace = null;
        }
    }

    internal static (int covered, int lit, int peak) Sample(RenderTexture source) {
        const int size = 64;
        var previous = RenderTexture.active;
        Texture2D read = null;
        RenderTexture copy = null;
        try {
            copy = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(source, copy);
            RenderTexture.active = copy;
            read = new Texture2D(size, size, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
            int covered = 0, lit = 0, peak = 0;
            foreach (var c in read.GetPixels32()) {
                if (c.a < 128) continue;
                int luma = (c.r + 2 * c.g + c.b) / 4;
                if (luma >= 96) lit++;
                if (luma > peak) peak = luma;
                covered++;
            }
            return (covered, lit, peak);
        } finally {
            RenderTexture.active = previous;
            if (copy) RenderTexture.ReleaseTemporary(copy);
            if (read) OutfitGeometry.Free(read);
        }
    }

    public void Dispose() {
        if (disposed) return;
        disposed = true;
        RestoreAssembly();
        assembling.Clear();
        try { hands?.Dispose(); bodies.Dispose(); }
        finally {
            Effect.Dispose();
            if (prepared) OutfitGeometry.Free(prepared);
            prepared = null;
            foreach (var host in hosts) host.Release();
            cameras.Clear();
            rejected.Clear();
            finished.Clear();
            hosts.Clear();
            index.Clear();
        }
    }
}
}
