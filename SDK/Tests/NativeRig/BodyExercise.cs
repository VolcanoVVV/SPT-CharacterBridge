using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CharacterBridge.Tests {
// No player objects or event hooks. Keep all renderers hidden even between samples.
internal static class BodyExercise {
    internal static IEnumerable<int> Run(Profile profile, GameObject prefab, string[] paths, Mesh[] parts) {
        if (parts.Length != 3 || parts.Length != profile.selectors.Length)
            throw new InvalidDataException("Incomplete body");
        var root = new GameObject("CharacterBridge isolated body");
        root.SetActive(false);
        try {
            var bones = ProbeSkeleton.Create(root, paths, parts[0]);
            var drivers = new List<SkinnedMeshRenderer>();
            foreach (var mesh in parts) {
                if (!mesh || mesh.bindposeCount != bones.Length) throw new InvalidDataException("Body bindpose count");
                var go = new GameObject(mesh.name);
                go.transform.SetParent(root.transform, false);
                var renderer = go.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = bones;
                renderer.rootBone = bones[0];
                drivers.Add(renderer);
            }
            Exception failure = null;
            void Prepare(Rig rig) {
                foreach (var renderer in rig.Model.GetComponentsInChildren<Renderer>(true))
                    renderer.forceRenderingOff = true;
            }
            root.SetActive(true);
            drivers[0].forceRenderingOff = true;
            if (OverviewRig.Select(drivers) != null) throw new InvalidOperationException("Adopted hidden head");
            drivers[0].forceRenderingOff = false;
            drivers.Add(drivers[1]);
            if (OverviewRig.Select(drivers) != null) throw new InvalidOperationException("Ambiguous top");
            drivers.RemoveAt(drivers.Count - 1);
            using (var bindings = new OverviewRig(root.transform, profile, prefab, drivers, error => failure = error, Prepare)) {
                if (failure != null) throw failure;
                var rig = bindings.Current;
                if (rig == null || !rig.Showing || !rig.SupportsHands || !rig.Preview)
                    throw new InvalidOperationException("Expected exactly one bound body");
                var pivot = rig.Skin.bones.Single(b => b && b.name == profile.root);
                var origin = pivot.position;
#if UNITY_EDITOR
                for (int i = 0; i < 16; i++) bindings.Tick();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 120; i++) bindings.Tick();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated != 0) throw new InvalidOperationException("Overview allocated " + allocated);
                Debug.Log("OVERVIEW PASS " + profile.id + " updates=120 bytes=" + allocated);
#endif
                for (int i = 0; i <= 30; i++) {
                    var offset = Vector3.right * (.06f * i / 30f);
                    root.transform.position = offset;
                    bool active = bindings.Tick();
                    if (failure != null) throw failure;
                    if (!active || bindings.Current != rig || !rig.Showing || !rig.Skin.forceRenderingOff ||
                        !(Vector3.Distance(pivot.position, origin + offset) <= .0001f))
                        throw new InvalidOperationException("Body lost its host at frame " + i);
                    foreach (var driver in drivers)
                        if (!driver.forceRenderingOff) throw new InvalidOperationException("Visible host");
                    yield return i;
                }
                // Release while still on the main thread and deactivate before yielding.
                root.SetActive(false);
                if (bindings.Tick()) throw new InvalidOperationException("Inactive preview remained bound");
                if (failure != null) throw failure;
                if (bindings.Current != null || drivers.Any(d => d.forceRenderingOff))
                    throw new InvalidOperationException("Host was not restored");
            }
        } finally {
            root.SetActive(false);
            if (Application.isPlaying) Object.Destroy(root);
            else Object.DestroyImmediate(root);
        }
    }
}
}
