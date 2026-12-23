using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CharacterBridge.Tests {
// Single-use, local preview only. The three proxy slots carry the verified role
// bind poses. Their transforms and meshes never become part of PlayerBody.
internal sealed class LiveOverview : IDisposable {
    readonly List<Renderer> hidden = new List<Renderer>();
    readonly GameObject actor;
    GameObject proxy;
    OverviewRig view;
    Transform pivot;
    Exception failure;
    bool disposed;
    internal int Frames { get; private set; }
    internal int VisibleFrames { get; private set; }
    internal int Matched { get; private set; }
    internal int Hidden => hidden.Count;
    internal float MaxDrift { get; private set; }
    internal Rig Current => view?.Current;

    internal LiveOverview(GameObject actor, Profile profile, GameObject prefab, string[] paths, Mesh[] meshes) {
        this.actor = actor;
        try {
            if (!actor || !actor.activeInHierarchy || meshes.Length != 3)
                throw new InvalidDataException("Missing overview body or role slots");
            string rootName = profile.joints.Single(j => j.source == profile.root).driver;
            var anchor = ResolveAnchor(actor, rootName, out var source);
            var bones = MapBones(anchor, profile, paths);
            proxy = new GameObject("CharacterBridge temporary overview slots");
            proxy.SetActive(false);
            var drivers = new List<SkinnedMeshRenderer>(3);
            foreach (var mesh in meshes) {
                if (!mesh || mesh.bindposeCount != bones.Length)
                    throw new InvalidDataException("Mismatched overview bind poses");
                var slot = new GameObject(mesh.name);
                slot.transform.SetParent(proxy.transform, false);
                slot.layer = source.gameObject.layer;
                var skin = slot.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.rootBone = anchor;
                skin.bones = bones;
                skin.shadowCastingMode = source.shadowCastingMode;
                drivers.Add(skin);
            }
            proxy.SetActive(true);
            view = new OverviewRig(proxy.transform, profile, prefab, drivers, error => failure ??= error);
            CheckBinding(anchor);
            pivot = Current.Skin.bones.Single(t => t && t.name == profile.root);
            // Take ownership only after the replacement is ready to render.
            foreach (var renderer in actor.GetComponentsInChildren<Renderer>(true)) {
                if (!renderer || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy)
                    continue;
                hidden.Add(renderer);
                renderer.forceRenderingOff = true;
            }
            if (hidden.Count == 0 || !source.forceRenderingOff)
                throw new InvalidDataException("No visible overview host");
        } catch {
            Dispose();
            throw;
        }
    }

    static Transform ResolveAnchor(GameObject actor, string rootName, out SkinnedMeshRenderer source) {
        source = null;
        Transform anchor = null;
        foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
            if (!skin || !skin.sharedMesh || !skin.enabled || !skin.gameObject.activeInHierarchy ||
                skin.forceRenderingOff || skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
            foreach (var bone in skin.bones) {
                if (!bone || bone.name != rootName) continue;
                if (anchor && anchor != bone) throw new InvalidDataException("Multiple overview skeletons");
                if (!anchor) { anchor = bone; source = skin; }
                break;
            }
        }
        if (!anchor) throw new InvalidDataException("No active overview skin references " + rootName);
        return anchor;
    }

    Transform[] MapBones(Transform anchor, Profile profile, string[] paths) {
        var byName = new Dictionary<string, Transform>(StringComparer.Ordinal);
        foreach (var t in anchor.GetComponentsInChildren<Transform>(true)) {
            var name = t.name;
            if (byName.ContainsKey(name)) byName[name] = null;
            else byName.Add(name, t);
        }
        var required = new HashSet<string>(profile.joints.Select(j => j.driver), StringComparer.Ordinal);
        var bones = new Transform[paths.Length];
        for (int i = 0; i < paths.Length; ++i) {
            string name = paths[i].Substring(paths[i].LastIndexOf('/') + 1);
            if (!byName.TryGetValue(name, out var bone) || !bone) continue;
            bones[i] = bone;
            required.Remove(name);
            Matched++;
        }
        if (required.Count != 0)
            throw new InvalidDataException("Missing or ambiguous overview joints: " + string.Join(", ", required));
        return bones;
    }

    void CheckBinding(Transform anchor) {
        if (failure != null) throw new InvalidOperationException("Overview pose failed", failure);
        var rig = Current;
        if (rig == null || !rig.Showing || !rig.Preview || !rig.SupportsHands || !anchor ||
            rig.Anchor != anchor || !rig.Skin.enabled || rig.Skin.forceRenderingOff || !rig.Model.activeInHierarchy)
            throw new InvalidOperationException("Live overview binding lost");
    }

    internal void Tick() {
        if (disposed || !actor || !actor.activeInHierarchy)
            throw new InvalidOperationException("Overview closed");
        var anchor = Current.Anchor;
        view.Tick();
        CheckBinding(anchor);
        var drift = Vector3.Distance(pivot.position, Current.RootTarget);
        if (!(drift <= .001f)) throw new InvalidOperationException("Overview root drift " + drift);
        MaxDrift = Mathf.Max(MaxDrift, drift);
        if (Current.Skin.isVisible) VisibleFrames++;
        Frames++;
    }

    public void Dispose() {
        if (disposed) return;
        disposed = true;
        // Restore all owned flags even if a component has already disappeared.
        Exception error = null;
        foreach (var renderer in hidden) {
            try {
                if (!renderer) continue;
                renderer.forceRenderingOff = false;
                if (renderer.forceRenderingOff) throw new InvalidOperationException("Host still hidden");
            } catch (Exception e) { error ??= e; }
        }
        hidden.Clear();
        try { view?.Dispose(); }
        catch (Exception e) { error ??= e; }
        view = null;
        if (proxy) {
            proxy.SetActive(false);
            if (Application.isPlaying) Object.Destroy(proxy);
            else Object.DestroyImmediate(proxy);
        }
        if (error != null || failure != null)
            throw new InvalidOperationException("Overview release", error ?? failure);
    }
}
}
