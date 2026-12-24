using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace CharacterBridge;

// Character inspection and hideout dance use a camera that is not part of the
// game's normal visibility query. ObjectCulling only covers registered dynamic
// objects. This bridge keeps the native PerfectCulling write path conservative
// while an inspection camera owns the frame, then restores the game's switch.
// The hook is deliberately reference counted because dance and inspection can
// overlap while a scene is being torn down.
internal static class PerfectCullingVisibility
{
    // Keep the interop assemblies in the loader's resolution graph. The
    // bridge uses reflection so it can still start on installations where the
    // optional culler is absent, but 5.0's generated interop must be loaded
    // before AccessTools can resolve the patch targets.
    static readonly Type RuntimeAnchor = typeof(Koenigz.PerfectCulling.PerfectCullingCamera);
    static readonly Type EftAnchor = typeof(Koenigz.PerfectCulling.EFT.AutocullVisibility);
    static readonly Type SwitcherAnchor = typeof(Koenigz.PerfectCulling.EFT.CullingGridContentSwitcher);
    static readonly List<ModulePatch> patches = new();
    static Action<string> log;
    static int leases;
    static bool installed;

    internal static bool Active => leases > 0;

    internal static void Install(Action<string> report)
    {
        if (installed) return;
        log = report;
        try
        {
            Enable(new AutocullVisibilityPatch());
            Enable(new PerfectCullingPreCullPatch());
            Enable(new PerfectCullingOptimizedPreCullPatch());
            installed = true;
            log?.Invoke("PerfectCulling visibility bridge active");
        }
        catch (Exception error)
        {
            DisablePatches();
            log?.Invoke("PerfectCulling visibility bridge unavailable: " + error.Message);
        }
    }

    internal static void Dispose()
    {
        leases = 0;
        SetNativeDynamicCulling(true);
        MarkCullingDirty();
        DisablePatches();
        installed = false;
        log = null;
    }

    internal static void Enter()
    {
        if (!installed) return;
        if (++leases != 1) return;
        SetNativeDynamicCulling(false);
        MarkCullingDirty();
        log?.Invoke("PerfectCulling inspection visibility enabled");
    }

    internal static void Exit()
    {
        if (leases <= 0) return;
        if (--leases != 0) return;
        SetNativeDynamicCulling(true);
        MarkCullingDirty();
        log?.Invoke("PerfectCulling inspection visibility restored");
    }

    static void Enable(ModulePatch patch)
    {
        patch.Enable();
        if (!patch.IsActive) throw new InvalidOperationException(patch.GetType().Name + " inactive");
        patches.Add(patch);
    }

    static void DisablePatches()
    {
        for (int i = patches.Count - 1; i >= 0; --i)
            try { patches[i].Disable(); } catch { }
        patches.Clear();
    }

    static Type TypeOf(string name)
    {
        if (name == "Koenigz.PerfectCulling.PerfectCullingCamera") return RuntimeAnchor;
        if (name == "Koenigz.PerfectCulling.EFT.AutocullVisibility") return EftAnchor;
        if (name == "Koenigz.PerfectCulling.EFT.CullingGridContentSwitcher") return SwitcherAnchor;
        return AccessTools.TypeByName(name);
    }

    static void SetNativeDynamicCulling(bool enabled)
    {
        try
        {
            var type = TypeOf("Koenigz.PerfectCulling.EFT.CullingGridContentSwitcher");
            var method = type == null ? null : AccessTools.Method(type, "SetCullDynamicObjects", new[] { typeof(bool) });
            method?.Invoke(null, new object[] { enabled });
        }
        catch (Exception error) { log?.Invoke("PerfectCulling dynamic switch failed: " + error.Message); }
    }

    static void MarkCullingDirty()
    {
        try
        {
            var type = TypeOf("Koenigz.PerfectCulling.PerfectCullingCamera");
            var property = type?.GetProperty("AllCameras", BindingFlags.Public | BindingFlags.Static);
            if (property?.GetValue(null) is not IEnumerable all) return;
            var method = AccessTools.Method(type, "SetDirty", Type.EmptyTypes);
            if (method == null) return;
            foreach (var item in all)
                if (item != null) method.Invoke(item, null);
        }
        catch (Exception error) { log?.Invoke("PerfectCulling dirty mark failed: " + error.Message); }
    }

    [IgnoreAutoPatch]
    sealed class AutocullVisibilityPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var type = TypeOf("Koenigz.PerfectCulling.EFT.AutocullVisibility") ??
                       throw new InvalidOperationException("AutocullVisibility type missing");
            return AccessTools.Method(type, "Set", new[] { typeof(MonoBehaviour), typeof(bool) }) ??
                   throw new InvalidOperationException("AutocullVisibility.Set missing");
        }

        [PatchPrefix]
        static void Prefix(MonoBehaviour __0, ref bool __1)
        {
            if (Active && __0) __1 = true;
        }
    }

    [IgnoreAutoPatch]
    sealed class PerfectCullingPreCullPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var type = TypeOf("Koenigz.PerfectCulling.PerfectCullingCamera") ??
                       throw new InvalidOperationException("PerfectCullingCamera type missing");
            return AccessTools.Method(type, "CamPreCull", new[] { typeof(Camera) }) ??
                   throw new InvalidOperationException("PerfectCullingCamera.CamPreCull missing");
        }

        [PatchPrefix]
        static bool Prefix(Camera __0) => !Active;
    }

    [IgnoreAutoPatch]
    sealed class PerfectCullingOptimizedPreCullPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var type = TypeOf("Koenigz.PerfectCulling.PerfectCullingCamera") ??
                       throw new InvalidOperationException("PerfectCullingCamera type missing");
            return AccessTools.Method(type, "CamPreCullOptimized", Type.EmptyTypes) ??
                   throw new InvalidOperationException("PerfectCullingCamera.CamPreCullOptimized missing");
        }

        [PatchPrefix]
        static bool Prefix() => !Active;
    }
}
