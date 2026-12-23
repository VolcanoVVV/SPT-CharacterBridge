using System;
using System.Collections.Generic;
using EFT.Water;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace CharacterBridge;

// 5.0 uses WaterContainer, not the old SSR registry. Start lazily on the
// first visible pair of feet. Share the broad phase and triangle cache.
internal sealed class WorldWater(Action<string> log) : IDisposable
{
    readonly Dictionary<MeshFilter, WaterMesh> surfaces = new();
    readonly List<WaterContainer> groups = new();
    int water, ground;
    bool started, added, removed, dirty = true, meshError, surfaceError, planeError;
    float scanAt;

    void Invalidate(WaterContainer group) => dirty = true;

    void Start()
    {
        started = true;
        water = LayerMask.GetMask("Water");
        ground = LayerMask.GetMask("HighPolyCollider", "Terrain", "LowPolyCollider", "Default");
        try
        {
            WaterContainer.OnAdd += Invalidate;
            added = true;
            WaterContainer.OnRemove += Invalidate;
            removed = true;
        }
        catch (Exception error) { log("Water notifications unavailable: " + error.Message); }
    }

    void Refresh()
    {
        if (!dirty && (added && removed || Time.time < scanAt)) return;
        dirty = false;
        scanAt = Time.time + 10;
        groups.Clear();
        surfaces.Clear();
        foreach (var candidate in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<WaterContainer>(),
            FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (candidate) groups.Add(candidate.Cast<WaterContainer>());
    }

    float Level(Vector3 sole)
    {
        Refresh();
        float plane = WetFoot.Dry;
        foreach (var group in groups)
        {
            if (!group || !group.isActiveAndEnabled) continue;
            var targets = group.Targets;
            if (targets == null) continue;
            int count = targets.Count;
            for (int i = 0; i < count; ++i)
            {
                var item = targets[i];
                if (item == null || !item.Enabled) continue;
                var renderer = item.Renderer;
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    !WaterMesh.Near(renderer.bounds, sole)) continue;
                var filter = item.MeshFilter;
                var mesh = item.Mesh;
                if (!filter || !mesh || !mesh.isReadable) continue;
                var matrix = filter.transform.localToWorldMatrix;
                if (!surfaces.TryGetValue(filter, out var surface) || !surface.Matches(mesh, matrix))
                    surfaces[filter] = surface = new WaterMesh(mesh, matrix);
                plane = Mathf.Max(plane, surface.Level(sole));
            }
        }
        return plane;
    }

    internal float Sample(Vector3 sole)
    {
        if (!started) Start();
        float plane = WetFoot.Dry;
        if (!planeError)
        {
            try { plane = WaterProbe.Plane(sole, water); }
            catch (Exception error) { planeError = true; log("Water plane unavailable: " + error.Message); }
        }
        if (plane == WetFoot.Dry && !meshError)
        {
            try { plane = Level(sole); }
            catch (Exception error) { meshError = true; log("Water mesh unavailable: " + error.Message); }
        }
        if (plane != WetFoot.Dry || surfaceError) return plane;
        try
        {
            if (Physics.Raycast(sole + Vector3.up * .16f, Vector3.down, out var hit, .23f, ground, QueryTriggerInteraction.Ignore))
            {
                var surface = hit.collider.GetComponent<BaseBallistic>();
                if (surface) return surface.GetSurfaceSound(hit.point) switch
                {
                    BaseBallistic.ESurfaceSound.Puddle => hit.point.y + .075f,
                    BaseBallistic.ESurfaceSound.Swamp => hit.point.y + .125f,
                    _ => WetFoot.Dry
                };
            }
        }
        catch (Exception error) { surfaceError = true; log("Water surface unavailable: " + error.Message); }
        return WetFoot.Dry;
    }

    public void Dispose()
    {
        try { if (added) WaterContainer.OnAdd -= Invalidate; }
        catch (Exception error) { log("Water add release: " + error.Message); }
        try { if (removed) WaterContainer.OnRemove -= Invalidate; }
        catch (Exception error) { log("Water remove release: " + error.Message); }
        added = removed = false;
        groups.Clear();
        surfaces.Clear();
    }
}
