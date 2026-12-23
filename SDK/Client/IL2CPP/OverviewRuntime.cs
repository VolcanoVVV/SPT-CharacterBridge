using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CharacterBridge;

// Opt-in preview only. Scan renderers only on the native OverallScreen.
// Unity objects, requests and renderer ownership stay on the LateUpdate thread.
internal sealed class OverviewRuntime(RoleDiscovery discovery, Action<string> log)
{
    private readonly OverviewSlot slot = new();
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
                view = current;
                actor = body;
                inspectAt = now + 500;
            }
            if (slot.Busy)
            {
                slot.Tick(!changed && body && discovery.TryVerified(key, out var stamp) && stamp == file);
                if (!slot.Busy) inspectAt = now + 500;
                return;
            }
            if (!body || now < inspectAt) return;
            inspectAt = now + 1000;
            var id = Inspect(body);
            if (id == null) return;
            key = CharacterAsset.Key(id);
            if (!discovery.TryVerified(key, out file) || !RoleDiscovery.StillCurrent(key, file)) return;
            slot.Begin(new Load(this, body, key, file));
        }
        catch (Exception error)
        {
            // A bad pack or unsupported call must not throw every frame.
            faulted = true;
            Release();
            log("Overview preview disabled until reset: " + error);
        }
    }

    private void ResetView()
    {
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
                if (profile.id != id) throw new InvalidDataException("Overview ID mismatch " + key);
                CharacterAsset.ResolveDisplay(profile, bundle, null, assets);
                rig = new OverviewRig(body.transform, profile, assets.Prefab, runtime.skins, error => failure ??= error);
                if (failure != null) throw new InvalidOperationException("Overview binding " + key, failure);
                if (rig.Current == null) return false;
                runtime.Report("Bound overview " + key);
                return true;
            }
            finally { runtime.skins.Clear(); }
        }

        public bool Update()
        {
            bool active = rig.Tick();
            if (failure != null) throw new InvalidOperationException("Overview update " + key, failure);
            return active;
        }

        public void Dispose()
        {
            try
            {
                rig?.Dispose();
                rig = null;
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
    }

    private void Report(string message) => log(message);
}
