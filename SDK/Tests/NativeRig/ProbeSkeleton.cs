using System;
using System.IO;
using UnityEngine;

namespace CharacterBridge.Tests {
internal static class ProbeSkeleton {
    internal static Transform[] Create(GameObject root, string[] paths, Mesh mesh) {
        var bind = mesh.bindposes;
        if (paths.Length == 0 || paths.Length != bind.Length) throw new InvalidDataException("Wrong bone count");
        var bones = new Transform[paths.Length];
        for (int i = 0; i < paths.Length; i++) {
            var name = paths[i].Substring(paths[i].LastIndexOf('/') + 1);
            var t = bones[i] = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            var m = bind[i].inverse;
            t.SetPositionAndRotation(m.GetColumn(3), m.rotation);
        }
        for (int i = 0; i < paths.Length; i++) {
            // Some host joints are intentionally absent from a skin's bindposes.
            for (int j = paths[i].LastIndexOf('/'); j > 0; j = paths[i].LastIndexOf('/', j - 1)) {
                int parent = Array.IndexOf(paths, paths[i].Substring(0, j));
                if (parent < 0) continue;
                bones[i].SetParent(bones[parent], true);
                break;
            }
        }
        return bones;
    }
}
}
