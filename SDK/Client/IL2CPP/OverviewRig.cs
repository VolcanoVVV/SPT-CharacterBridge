using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// One loaded PlayerModelView. Accept a complete, unambiguous outfit only.
// Never include inactive pooled objects, another view or another mod's hidden slots.
internal sealed class OverviewRig : IDisposable {
    readonly BodyBindings bindings;
    readonly Transform owner;
    static readonly Action<Rig> Pose = rig => rig.UpdatePose();
    internal Rig Current => bindings.Count == 1 ? bindings[0] : null;

    internal static string Select(List<SkinnedMeshRenderer> skins) {
        string selected = null;
        foreach (var top in skins) {
            string name = VisibleName(top);
            if (name == null || !name.EndsWith("_top", StringComparison.Ordinal)) continue;
            string id = name.Substring(0, name.Length - 4);
            if (id.Length < 2 || id.Length > 30) continue;
            string head = id + "_head", bottom = id + "_bottom";
            int heads = 0, legs = 0;
            foreach (var skin in skins) {
                string slot = VisibleName(skin);
                if (slot == head) heads++;
                if (slot == bottom) legs++;
            }
            if (heads == 0 || legs == 0) continue;
            if (heads != 1 || legs != 1 || selected != null) return null;
            selected = id;
        }
        return selected;
    }

    static string VisibleName(SkinnedMeshRenderer skin) {
        if (!skin || !skin.enabled || skin.forceRenderingOff || !skin.gameObject.activeInHierarchy) return null;
        var mesh = skin.sharedMesh;
        return mesh ? mesh.name : null;
    }

    internal OverviewRig(Transform owner, Profile profile, GameObject prefab, List<SkinnedMeshRenderer> skins,
                         Action<Exception> report, Action<Rig> prepare = null) {
        if (!owner) throw new ArgumentNullException(nameof(owner));
        this.owner = owner;
        bindings = new BodyBindings(profile, prefab, rig => {
            foreach (var driver in rig.Drivers)
                if (!driver.transform.IsChildOf(owner)) throw new InvalidOperationException("Foreign overview driver");
            rig.SetPreview(true);
            prepare?.Invoke(rig);
        }, report);
        try {
            if (Select(skins) == profile.id) bindings.Reconcile(skins);
            if (Current == null || !Current.Showing) Dispose();
        } catch {
            Dispose();
            throw;
        }
    }

    internal bool Tick() {
        var rig = Current;
        if (rig == null) return false;
        if (owner && owner.gameObject.activeInHierarchy) {
            foreach (var driver in rig.Drivers) {
                if (!driver || !driver.transform.IsChildOf(owner)) {
                    Dispose();
                    return false;
                }
            }
            bindings.Update(Pose);
            if (Current != null && rig.Showing) return true;
        }
        Dispose();
        return false;
    }

    public void Dispose() => bindings.Dispose();
}
}
