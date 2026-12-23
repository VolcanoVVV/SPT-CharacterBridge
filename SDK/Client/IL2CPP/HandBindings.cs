using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// One role can own multiple renderer instances. Record the skeleton by identity:
// EFT can recycle a renderer without changing its mesh or even its root.
internal sealed class HandBindings : IDisposable {
    sealed class Entry {
        internal ArmSkin Fit;
        internal Transform Root;
        internal bool Reported;
        internal Transform[] Bones;

        internal bool Matches(SkinnedMeshRenderer skin) {
            if (!Fit.Valid || !Root || skin.rootBone != Root) return false;
            var current = skin.bones;
            if (current.Length != Bones.Length) return false;
            for (int i = 0; i < Bones.Length; i++)
                if (!Bones[i] || Bones[i] != current[i]) return false;
            return true;
        }
    }

    readonly Profile profile;
    readonly SkinnedMeshRenderer avatar;
    readonly HandValues values;
    readonly Action<Exception> report;
    readonly List<Entry> live = new List<Entry>();
    internal Action<SkinnedMeshRenderer> MeshChanged;
    internal Action<string> Log;
    bool disposed;
    internal int Count => live.Count;

    internal HandBindings(Profile profile, SkinnedMeshRenderer avatar, HandValues values, Action<Exception> report) {
        this.profile = profile;
        this.avatar = avatar;
        this.values = values;
        this.report = report ?? throw new ArgumentNullException(nameof(report));
    }

    static bool Active(SkinnedMeshRenderer skin) =>
        skin && skin.enabled && skin.gameObject.activeInHierarchy;

    // Called only on assembly, pool or visibility changes. Fetch bone arrays here,
    // never while iterating stable poses.
    internal void Reconcile(List<SkinnedMeshRenderer> visible) {
        if (disposed) return;
        for (int i = live.Count - 1; i >= 0; i--) {
            var entry = live[i];
            var skin = entry.Fit.Skin;
            if (!Active(skin) || !visible.Contains(skin) || !entry.Matches(skin)) Drop(i);
        }
        foreach (var skin in visible) {
            if (!Active(skin)) continue;
            bool owned = false;
            foreach (var entry in live)
                if (skin == entry.Fit.Skin) { owned = true; break; }
            if (owned) continue;
            var mesh = skin.sharedMesh;
            if (!mesh || mesh.name != profile.firstPerson || !skin.rootBone) continue;
            var bones = skin.bones;
            if (bones.Length == 0 || bones.Length != mesh.bindposeCount) continue;
            Transform[] snapshot = bones;
            if (Array.Exists(snapshot, t => !t)) continue;
            var next = new Entry { Root = skin.rootBone, Bones = snapshot };
            try {
                var extension = RoleModule.Find(profile.id);
                next.Fit = ArmSkin.Bind(profile, avatar, skin, values,
                    extension == null ? null : extension.CreateFirstPerson, out var route);
                if (!next.Fit.Valid) throw new InvalidOperationException("Failed hand binding " + profile.id);
                if (skin.sharedMesh != mesh) MeshChanged?.Invoke(skin);
                Log?.Invoke($"First person hands {profile.id} route={route} bones={bones.Length}");
                live.Add(next);
            } catch (Exception error) {
                Release(next);
                report(error);
            }
        }
    }

    internal void Update(float strength, MotionContacts.Quality quality, Camera camera = null) {
        for (int i = live.Count - 1; i >= 0; i--) {
            var entry = live[i];
            var fit = entry.Fit;
            try {
                if (Active(fit.Skin) && entry.Root && fit.Skin.rootBone == entry.Root && fit.Valid) {
                    if (camera && (!fit.Custom || (camera.cullingMask & (1 << fit.Skin.gameObject.layer)) == 0)) continue;
                    fit.ContactQuality = quality;
                    if (fit.Set(strength)) MeshChanged?.Invoke(fit.Skin);
                    if (!entry.Reported && camera && fit.Driver is FirstPersonHands.Binding binding) {
                        entry.Reported = true;
                        Log?.Invoke($"Hand pose {profile.id} camera={camera.name} scale={fit.Scale:F3} " +
                            $"knuckles={binding.CorrectedVertices} rest={binding.RestWeight:F0}");
                    }
                    continue;
                }
            } catch (Exception error) {
                Drop(i);
                report(error);
                continue;
            }
            Drop(i);
        }
    }

    internal ArmSkin Visible(Camera camera) {
        foreach (var entry in live) {
            var skin = entry.Fit.Skin;
            if (Active(skin) && !skin.forceRenderingOff && entry.Fit.Valid &&
                (camera.cullingMask & (1 << skin.gameObject.layer)) != 0) return entry.Fit;
        }
        return null;
    }

    void Release(Entry entry) {
        try {
            var skin = entry.Fit?.Skin;
            var before = skin ? skin.sharedMesh : null;
            entry.Fit?.Dispose();
            if (skin && skin.sharedMesh != before) MeshChanged?.Invoke(skin);
        }
        catch (Exception error) { report(error); }
    }
    void Drop(int index) {
        var entry = live[index];
        live.RemoveAt(index);
        Release(entry);
    }
    public void Dispose() {
        if (disposed) return;
        disposed = true;
        while (live.Count != 0) Drop(live.Count - 1);
    }
}
}
