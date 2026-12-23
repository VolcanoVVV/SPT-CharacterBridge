using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CharacterBridge;

// Opt-in preview only. Scan renderers only on the native OverallScreen.
// Unity objects, requests and renderer ownership stay on the LateUpdate thread.
internal sealed class OverviewRuntime(RoleDiscovery discovery, Action<string> log, PortraitConfiguration rendering)
{
    private readonly PortraitResources resources = new();
    private int terrainMask;
    private readonly OverviewSlot slot = new();
    private readonly OverviewDemand demand = new();
    private readonly List<SkinnedMeshRenderer> skins = new();
    private EFT.UI.OverallScreen screen;
    private EFT.UI.PlayerModelView view;
    private EFT.PlayerBody actor;
    private long searchAt, inspectAt;
    private string key;
    private RoleDiscovery.FileStamp file;
    private bool faulted;

    internal void Tick(bool enabled)
    {
        try
        {
            if (!enabled || !discovery.HasVerified)
            {
                ResetView();
                slot.Tick(false);
                if (!slot.Busy) resources.Release();
                return;
            }
            long now = Environment.TickCount64;
            if (faulted) return;
            if (screen && !screen.gameObject.activeInHierarchy) screen = null;
            if (!screen && now >= searchAt)
            {
                searchAt = now + 1000;
                screen = OverviewView.Find();
            }
            var current = OverviewView.Read(screen, out var body);
            bool changed = current != view || actor != body;
            if (changed)
            {
                demand.Clear();
                view = current;
                actor = body;
                inspectAt = now + 500;
            }
            if (slot.Busy)
            {
                try { slot.Tick(!changed && body && discovery.TryVerified(key, out var stamp) && stamp == file); }
                catch (Exception error) { Reject(error); }
                if (!slot.Busy) inspectAt = now + 500;
                return;
            }
            if (!body || now < inspectAt) return;
            inspectAt = now + 1000;
            var id = Inspect(body);
            if (id == null) return;
            key = CharacterAsset.Key(id);
            if (!discovery.TryVerified(key, out file) || !demand.Allow(key, file, now)) return;
            try
            {
                if (RoleDiscovery.StillCurrent(key, file)) slot.Begin(new Load(this, body, key, file));
            }
            catch (Exception error) { Reject(error); }
        }
        catch (Exception error)
        {
            // A failure accessing the native UI must not throw every frame.
            faulted = true;
            Release();
            log("Overview preview disabled until reset: " + error);
        }
    }

    private void Reject(Exception error)
    {
        demand.Reject();
        log("Skipped overview " + key + " until outfit, view or file changes: " + error);
    }

    private void ResetView()
    {
        demand.Clear();
        screen = null;
        view = null;
        actor = null;
        searchAt = inspectAt = 0;
        faulted = false;
    }

    private void Release()
    {
        try { slot.Dispose(); }
        catch (Exception error) { log("Overview release failed: " + error); }
    }

    internal void Suspend()
    {
        ResetView();
        Release();
        try { resources.Dispose(); }
        catch (Exception error) { log("Portrait release failed: " + error); }
    }

    private PortraitRoleSettings BindRole(Rig rig) => rendering.BindRole(rig);
    private GazeSettings Gaze => rendering.Gaze;

    private void ApplyStyle(Portrait fx, PortraitRoleSettings role, OverviewMotion motion, bool initial)
    {
        if (!rendering.Refresh() && !initial) return;
        if (!resources.Active)
        {
            terrainMask = LayerMask.GetMask("HighPolyCollider", "Terrain", "LowPolyCollider", "Default", "StaticObject");
            resources.Activate();
            log("Portrait Unity 6 EdgeResolve and SceneReceiver ready");
        }
        rendering.Style.Apply(resources.Contour, terrainMask);
        rendering.Style.Apply(fx);
        role.Apply(fx, motion);
    }

    private string Inspect(EFT.PlayerBody body)
    {
        try
        {
            Collect(body);
            return OverviewRig.Select(skins);
        }
        finally { skins.Clear(); }
    }

    private void Collect(EFT.PlayerBody body)
    {
        foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            skins.Add(skin);
    }

    private sealed class Load(OverviewRuntime runtime, EFT.PlayerBody body, string key,
                              RoleDiscovery.FileStamp file) : IOverviewLoad
    {
        private AssetBundleCreateRequest request = AssetBundle.LoadFromFileAsync(file.Path)
            ?? throw new IOException("Cannot request " + key);
        private AssetBundle bundle;
        private OverviewRig rig;
        private OverviewMotion motion;
        private OverviewPortrait portrait;
        private OverviewOptics optics;
        private OverviewGaze gaze;
        private PortraitRoleSettings role;
        private Exception failure;
        public bool IsDone => request.isDone;

        public bool Bind()
        {
            bundle = request.assetBundle;
            request = null;
            if (!bundle) throw new InvalidDataException("Unavailable overview bundle " + key);
            if (!RoleDiscovery.StillCurrent(key, file)) return false;
            try
            {
                runtime.Collect(body);
                string id = OverviewRig.Select(runtime.skins);
                if (id == null || CharacterAsset.Key(id) != key) return false;
                var profile = CharacterAsset.ReadDisplay(bundle, key, out var assets);
                OverviewDemand.Validate(id, profile);
                runtime.resources.LoadEyes(runtime.Report);
                var shader = CharacterAsset.ResolveDisplay(profile, bundle, runtime.resources.Renderer(assets.Addresses), assets);
                rig = new OverviewRig(body.transform, profile, assets.Prefab, runtime.skins, error => failure ??= error,
                    candidate => motion = new OverviewMotion(candidate, bundle, assets, Environment.TickCount));
                if (failure != null) throw new InvalidOperationException("Overview binding " + key, failure);
                if (rig.Current == null)
                {
                    runtime.demand.Incomplete(Environment.TickCount64);
                    return false;
                }
                role = runtime.BindRole(rig.Current);
                portrait = new OverviewPortrait(rig.Current, shader, file.Crc, runtime.Report);
                runtime.ApplyStyle(portrait.Effect, role, motion, true);
                optics = new OverviewOptics(rig.Current, portrait.Effect, role.Eyes, runtime.Report);
                gaze = new OverviewGaze(rig.Current, runtime.Gaze, runtime.Report);
                portrait.Observed = gaze.Observed;
                runtime.Report($"Overview eyes {id} layout={profile.optics.origin} enabled={role.Eyes.enabled} active={optics.Active} film={EyeDriver.Filter != null} lids={optics.Lids}");
                runtime.demand.Clear();
                runtime.Report("Bound overview " + key);
                return true;
            }
            finally { runtime.skins.Clear(); }
        }

        public bool Update()
        {
            gaze.Restore();
            optics.Restore();
            bool active = rig.Tick();
            if (failure != null) throw new InvalidOperationException("Overview update " + key, failure);
            if (active)
            {
                runtime.ApplyStyle(portrait.Effect, role, motion, false);
                motion.Tick(Time.unscaledDeltaTime, optics, gaze);
                portrait.Tick();
            }
            return active;
        }

        public void Dispose()
        {
            try
            {
                try
                {
                    try { ReleaseEyes(); }
                    finally { portrait?.Dispose(); }
                }
                finally
                {
                    portrait = null;
                    role = null;
                    try { motion?.Dispose(); }
                    finally
                    {
                        motion = null;
                        rig?.Dispose();
                        rig = null;
                    }
                }
            }
            finally
            {
                // A pending request is normally drained asynchronously by OverviewSlot.
                // Only a terminal suspension can require completion here.
                var pending = request;
                request = null;
                var owned = bundle;
                bundle = null;
                if (pending != null) owned = pending.assetBundle;
                if (owned) owned.Unload(true);
            }
            if (failure != null) runtime.Report("Overview rig failure " + failure);
        }

        private void ReleaseEyes()
        {
            if (portrait != null) portrait.Observed = null;
            try { gaze?.Dispose(); }
            finally { gaze = null; optics?.Dispose(); optics = null; }
        }
    }

    private void Report(string message) => log(message);
}
