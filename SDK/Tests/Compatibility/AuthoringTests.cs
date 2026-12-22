using System;
using UnityEngine;

// Minimal inputs to run the actual hook dispatcher without launching Unity.
namespace UnityEngine
{
    public sealed class Mesh { }
    public sealed class Material { }
    public sealed class SkinnedMeshRenderer
    {
        public int Reads;
        public readonly Material Surface = new();
        public Material[] sharedMaterials { get { Reads++; return new[] { Surface }; } }
    }
}

public sealed class CharacterRecipe
{
    public sealed class RigData { public bool bakedContour; }
    public readonly RigData rig = new();
}

internal static class AuthoringTests
{
    sealed class Legacy : RoleAuthoring
    {
        internal int Calls;
        public override void BeforeBake(CharacterRecipe recipe) => Calls++;
    }

    sealed class Custom : RoleAuthoring
    {
        internal Material Applied;
        public override void BeforeBake(CharacterRecipe recipe) => throw new Exception("duplicate recipe callback");
        public override void BeforeBake(CharacterRecipe recipe, Material[] materials)
        {
            if (Applied != null || recipe.rig.bakedContour) throw new Exception("stale guide or duplicate callback");
            Applied = materials[0];
            recipe.rig.bakedContour = true;
        }
    }

    internal static void Run()
    {
        var recipe = new CharacterRecipe();
        var skin = new SkinnedMeshRenderer();
        RoleAuthoring.ApplyBeforeBake(null, recipe, skin, true);
        if (!recipe.rig.bakedContour || skin.Reads != 0) throw new Exception("no-extension path");

        var custom = new Custom();
        RoleAuthoring.ApplyBeforeBake(custom, recipe, skin, false);
        if (!recipe.rig.bakedContour || custom.Applied != skin.Surface || skin.Reads != 1)
            throw new Exception("authored guide or material identity");

        var legacy = new Legacy();
        RoleAuthoring.ApplyBeforeBake(legacy, recipe, skin, false);
        if (legacy.Calls != 1 || recipe.rig.bakedContour) throw new Exception("legacy or stale guide");
        Console.WriteLine("PASS optional, recipe-only and material-aware bake hooks");
    }
}
