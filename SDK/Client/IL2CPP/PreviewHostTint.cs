using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CharacterBridge {
// Old Unity 6 Host bundles omitted the default for the morph tint uniform.
// Correct only owned copies. Never change an imported/shared material, an
// unrelated shader or a later replacement made by the game.
internal sealed class PreviewHostTint : IDisposable {
    readonly SkinnedMeshRenderer skin;
    readonly Material[] original;
    readonly Material[] copies;

    PreviewHostTint(SkinnedMeshRenderer skin, Material[] original) {
        this.skin = skin;
        this.original = original;
        copies = new Material[original.Length];
    }

    internal static PreviewHostTint Attach(SkinnedMeshRenderer skin) {
        Material[] slots = skin.sharedMaterials;
        PreviewHostTint lease = null;
        try {
            for (int i = 0; i < slots.Length; ++i) {
                var material = slots[i];
                if (!material || material.HasProperty("_CBTint") || !material.HasProperty("_CBMmd") ||
                    !material.HasProperty("_Region") || material.shader.name != "CharacterBridge/Host") continue;
                if (lease == null) lease = new PreviewHostTint(skin, (Material[])slots.Clone());
                var copy = lease.copies[i] = new Material(material) { hideFlags = HideFlags.HideAndDontSave };
                copy.SetVector("_CBTint", Vector4.one);
                slots[i] = copy;
            }
            if (lease != null) skin.sharedMaterials = slots;
            return lease;
        } catch { lease?.Dispose(); throw; }
    }

    public void Dispose() {
        try {
            if (!skin) return;
            Material[] slots = skin.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < copies.Length && i < slots.Length; ++i) {
                if (!copies[i] || slots[i] != copies[i]) continue;
                slots[i] = original[i];
                changed = true;
            }
            if (changed) skin.sharedMaterials = slots;
        } finally {
            foreach (var copy in copies) {
                if (!copy) continue;
                if (Application.isPlaying) Object.Destroy(copy);
                else Object.DestroyImmediate(copy);
            }
        }
    }
}
}
