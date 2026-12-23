using System;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP;
using EFT.InventoryLogic;
using EFT.UI;
using UnityEngine;

namespace CharacterBridge;

internal sealed partial class OverviewRuntime
{
    readonly Camera.CameraCallback submitLenses;
    readonly HashSet<Renderer> lensTargets = new();
    readonly Dictionary<Camera, CameraImage> images = new();
    LensPass lenses;
    bool lensError, reportedLens;

    static void LensCamera(CameraImage __instance, Camera __0)
    {
        var current = listener;
        if (current != null && current.mainThread == Environment.CurrentManagedThreadId &&
            __instance && __0 && __instance.targetCamera == __0) current.images[__0] = __instance;
    }

    static void ReleaseCamera(CameraImage __instance)
    {
        var current = listener;
        if (current == null || current.mainThread != Environment.CurrentManagedThreadId || !__instance) return;
        try
        {
            var camera = __instance.targetCamera;
            if (!camera || !current.images.Remove(camera)) return;
            current.lenses?.End(camera);
            current.lenses?.Detach(camera);
        }
        catch (Exception error) { current.DisableLenses(error); }
    }

    void DisableLenses(Exception e)
    {
        lensError = true;
        log("Workshop preview lenses disabled: " + e);
        DisposeLenses();
    }

    void DisposeLenses()
    {
        var previous = lenses;
        lenses = null;
        images.Clear();
        lensTargets.Clear();
        try { previous?.Dispose(); }
        catch (Exception e) { log("Preview lens cleanup: " + e.Message); }
    }

    void RestoreLenses(Camera camera = null)
    {
        if (lenses == null) return;
        try
        {
            lenses.End(camera);
            if (!camera) lenses.Detach();
        }
        catch (Exception e) { DisableLenses(e); }
    }

    void IncludeLens(Transform root)
    {
        foreach (var item in root.GetComponentsInChildren<Renderer>(false)) if (item) lensTargets.Add(item);
    }

    // Fit rigid equipment first. Borrow only a single compatible Portrait
    // surface. Never change the avatar or lens material permanently.
    void SubmitLenses(Camera camera)
    {
        if (!subscribed || lensError || !camera || !camera.targetTexture || lenses?.Busy == true) return;
        try
        {
            lenses?.Detach(camera);
            if (!rendering.SmoothLenses || camera.actualRenderingPath != RenderingPath.DeferredShading ||
                camera.rect != new Rect(0, 0, 1, 1) || camera.targetTexture.antiAliasing > 1 ||
                camera.cameraType is not (CameraType.Game or CameraType.Preview)) return;
            images.TryGetValue(camera, out var image);
            var view = image ? image.GetComponentInParent<PlayerModelView>(true) : null;
            if (!view) view = camera.GetComponentInParent<PlayerModelView>(true);
            if (!view || !view.LoadingComplete || !view.PlayerBody) return;
            var body = view.PlayerBody;
            var slots = body.SlotViews;
            int count = slots?.Count ?? 0;
            for (int i = 0; i < count; ++i)
            {
                var slot = slots.GetByIndex(i);
                if (slot?.EquipmentSlot != EquipmentSlot.Eyewear) continue;
                if (slot.Renderers is { } items) foreach (var item in items) if (item) lensTargets.Add(item);
                if (slot.Model) IncludeLens(slot.Model.transform);
                if (slot.Dresses is { } dresses) foreach (var dress in dresses) if (dress) IncludeLens(dress.transform);
            }
            rendering.Workshop?.IncludeProxies(body, lensTargets);
            if (lensTargets.Count == 0) return;
            if (lenses == null)
            {
                if (IL2CPPChainloader.Instance.Plugins.ContainsKey("volcano.previewlens"))
                {
                    lensError = true;
                    log("Standalone Preview Lens owns eyewear");
                    return;
                }
                lenses = LensPass.FromEmbedded();
            }
            lenses.Stage(camera, lensTargets);
            if (lenses.Count == 0) return;
            RenderTexture shared = null;
            if (!rendering.SharingFailed && (rendering.Workshop?.UsePortrait2 ?? rendering.Shared))
                foreach (var role in roles.Values)
                {
                    var fx = role.stage?.Effect;
                    if (fx == null || !fx.HasView(camera)) continue;
                    if (shared) { shared = null; break; }
                    shared = fx.LensTarget(camera);
                }
            lenses.Submit(camera, shared);
            if (lenses.Attached && rendering.Workshop?.ObserveFrames == true)
                rendering.Workshop.ObserveLens(camera, shared);
            if (!reportedLens && lenses.Attached)
            {
                reportedLens = true;
                log($"Workshop lenses slots={lenses.Count} shared={(bool)shared}");
            }
        }
        catch (Exception error) { DisableLenses(error); }
        finally { lensTargets.Clear(); }
    }
}
