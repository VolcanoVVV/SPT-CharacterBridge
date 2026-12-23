using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// One verified role, potentially shared by several actors and preview windows.
// Reconcile only after a roster change. Never adopt an override owned by another mod.
internal sealed class BodyBindings : IDisposable {
    readonly Profile profile;
    readonly GameObject prefab;
    readonly Matcher matcher;
    readonly List<Rig> live = new List<Rig>();
    readonly List<SkinnedMeshRenderer[]> wanted = new List<SkinnedMeshRenderer[]>();
    readonly HashSet<SkinnedMeshRenderer> owned = new HashSet<SkinnedMeshRenderer>();
    readonly Action<Rig> prepare;
    readonly Action<Rig> releasing;
    readonly Action<Exception> report;
    bool disposed;

    internal BodyBindings(Profile profile, GameObject prefab, Action<Rig> prepare, Action<Exception> report,
                          Action<Rig> releasing = null) {
        this.profile = profile;
        this.prefab = prefab;
        this.prepare = prepare;
        this.releasing = releasing;
        this.report = report ?? throw new ArgumentNullException(nameof(report));
        matcher = new Matcher(profile);
    }

    // A verified player can retain equipped drivers across first/third-person switches.
    // Preview entries still require visible drivers and never bypass an external override.
    internal Func<SkinnedMeshRenderer, bool> RetainHidden;
    internal int Count => live.Count;
    internal float Size { get; set; } = 1f;
    internal Rig this[int i] => live[i];

    static bool Same(SkinnedMeshRenderer[] a, SkinnedMeshRenderer[] b) {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    internal void Reconcile(List<SkinnedMeshRenderer> visible) {
        if (disposed) return;
        try {
            foreach (var rig in live)
                if (rig.Showing)
                    foreach (var driver in rig.Drivers)
                        if (driver) owned.Add(driver);
            wanted.AddRange(matcher.Groups(visible, RetainHidden, owned));

            // Release obsolete groups first. A replacement can share two of three drivers.
            for (int i = live.Count - 1; i >= 0; i--) {
                var rig = live[i];
                int keep = -1;
                if (rig.Size == Size && rig.Valid(true))
                    for (int j = 0; j < wanted.Count; j++)
                        if (Same(wanted[j], rig.Drivers)) { keep = j; break; }
                if (keep >= 0) wanted.RemoveAt(keep);
                else Drop(i);
            }
            foreach (var group in wanted) {
                Rig candidate = null;
                try {
                    candidate = new Rig(profile, prefab, group, Size) { RetainHidden = RetainHidden };
                    prepare?.Invoke(candidate);
                    candidate.Show();
                    live.Add(candidate);
                } catch (Exception error) {
                    Release(candidate);
                    report(error);
                }
            }
        } finally {
            wanted.Clear();
            owned.Clear();
        }
    }

    internal void Update(Action<Rig> pose) {
        for (int i = live.Count - 1; i >= 0; i--) {
            var rig = live[i];
            try {
                if (rig.Valid()) {
                    pose(rig);
                    rig.SyncVisibility();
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

    void Release(Rig rig) {
        try { if (rig != null) releasing?.Invoke(rig); }
        catch (Exception error) { report(error); }
        try { rig?.Dispose(); }
        catch (Exception error) { report(error); }
    }

    void Drop(int index) {
        var rig = live[index];
        live.RemoveAt(index);
        Release(rig);
    }

    public void Dispose() {
        if (disposed) return;
        disposed = true;
        while (live.Count != 0) Drop(live.Count - 1);
    }
}
}
