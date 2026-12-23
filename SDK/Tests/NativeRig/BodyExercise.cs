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
                rig.SetPreview(true);
                foreach (var renderer in rig.Model.GetComponentsInChildren<Renderer>(true))
                    renderer.forceRenderingOff = true;
            }
            using (var bindings = new BodyBindings(profile, prefab, Prepare, error => failure = error)) {
                root.SetActive(true);
                bindings.Reconcile(drivers);
                if (failure != null) throw failure;
                if (bindings.Count != 1 || !bindings[0].Showing || !bindings[0].SupportsHands)
                    throw new InvalidOperationException("Expected exactly one bound body");
                var rig = bindings[0];
                var pivot = rig.Skin.bones.Single(b => b && b.name == profile.root);
                var origin = pivot.position;
                Action<Rig> pose = current => current.UpdatePose();
                for (int i = 0; i <= 30; i++) {
                    var offset = Vector3.right * (.06f * i / 30f);
                    root.transform.position = offset;
                    bindings.Update(pose);
                    if (failure != null) throw failure;
                    if (bindings.Count != 1 || !rig.Showing || !rig.Skin.forceRenderingOff ||
                        !(Vector3.Distance(pivot.position, origin + offset) <= .0001f))
                        throw new InvalidOperationException("Body lost its host at frame " + i);
                    foreach (var driver in drivers)
                        if (!driver.forceRenderingOff) throw new InvalidOperationException("Visible host");
                    yield return i;
                }
                // Release while still on the main thread and deactivate before yielding.
                bindings.Reconcile(new List<SkinnedMeshRenderer>());
                if (failure != null) throw failure;
                if (bindings.Count != 0 || drivers.Any(d => d.forceRenderingOff))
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
