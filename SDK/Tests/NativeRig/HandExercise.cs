using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CharacterBridge.Tests;

internal sealed class HandExercise : IDisposable
{
    private readonly Transform[] bones;
    private readonly Quaternion[] rotations;
    private readonly bool[] digits;
    private readonly Mesh source, baked;
    private readonly SkinnedMeshRenderer skin;
    private readonly ArmSkin fit;
    private readonly int shape;
    private Vector3[] open;
    internal float Distance { get; private set; }
    internal float? Error { get; private set; }

    internal HandExercise(GameObject root, string[] paths, Mesh mesh, SkinnedMeshRenderer avatar,
        Profile profile, string expected)
    {
        source = mesh;
        var bind = mesh.bindposes;
        if (paths.Length != bind.Length) throw new InvalidDataException("Wrong bone count");
        bones = new Transform[paths.Length];
        digits = new bool[paths.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            string name = paths[i].Split('/')[^1];
            var t = bones[i] = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            var m = bind[i].inverse;
            t.SetPositionAndRotation(m.GetColumn(3), m.rotation);
            digits[i] = name.Contains("Digit");
        }
        for (int i = 0; i < paths.Length; i++)
        {
            int separator = paths[i].LastIndexOf('/');
            if (separator < 0) continue;
            int parent = Array.IndexOf(paths, paths[i][..separator]);
            if (parent >= 0) bones[i].SetParent(bones[parent], true);
        }
        rotations = bones.Select(t => t.localRotation).ToArray();
        skin = root.AddComponent<SkinnedMeshRenderer>();
        skin.enabled = false;
        skin.sharedMesh = mesh;
        skin.bones = bones;
        skin.rootBone = bones[0];
        shape = mesh.GetBlendShapeIndex("PMX_Rest");
        if (shape >= 0) skin.SetBlendShapeWeight(shape, 17);
        fit = ArmSkin.Bind(profile, avatar, skin, new HandValues(), null, out string route);
        try
        {
            if (route != expected || !fit.Valid) throw new InvalidDataException($"Expected {expected}, got {route}");
            if ((fit.Driver is FirstPersonHands.Binding) != (expected == "rest"))
                throw new InvalidDataException("Unexpected hand driver");
            fit.ContactQuality = MotionContacts.Quality.High;
            baked = new Mesh();
        }
        catch { fit.Dispose(); throw; }
    }

    internal void Step(int frame)
    {
        var bend = Quaternion.AngleAxis(48f * frame / 30f, Vector3.forward);
        for (int i = 0; i < bones.Length; i++)
            if (digits[i]) bones[i].localRotation = rotations[i] * bend;
        fit.Set(1);
        if (!fit.Valid || skin.sharedMesh == source || fit.Set(1))
            throw new InvalidOperationException("Unstable mesh ownership");
        if (fit.Driver is FirstPersonHands.Binding binding)
        {
            for (int side = 0; side < 2; side++)
            {
                var result = binding.Markers(side);
                float error = Vector3.Distance(result.target, result.actual);
                if (!(error <= .0001f) || result.digits != 5) throw new InvalidOperationException("Palm drift");
                Error = Math.Max(Error.GetValueOrDefault(), error);
            }
        }
        if (frame != 0 && frame != 30) return;
        skin.BakeMesh(baked);
        Vector3[] points = baked.vertices;
        if (points.Length != source.vertexCount || points.Any(p => !(p.sqrMagnitude < 100)))
            throw new InvalidDataException("Invalid skinned vertices");
        if (frame == 0) { open = points; return; }
        for (int i = 0; i < points.Length; i++)
            Distance = Math.Max(Distance, Vector3.Distance(open[i], points[i]));
        if (Distance < .0001f) throw new InvalidOperationException("Rigid fingers");
    }

    public void Dispose()
    {
        try
        {
            fit.Dispose();
            if (fit.Valid || skin.sharedMesh != source || (shape >= 0 && skin.GetBlendShapeWeight(shape) != 17))
                throw new InvalidOperationException("Original mesh or weight not restored");
            var current = skin.bones;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != current[i]) throw new InvalidOperationException("Replaced host bone");
        }
        finally { Object.Destroy(baked); }
    }
}
