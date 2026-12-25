using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge;

// Character inspection and hideout dance use a camera that is not part of the
// game's normal visibility query. ObjectCulling only covers registered dynamic
// objects. This bridge keeps the native PerfectCulling write path conservative
// while an inspection camera owns the frame, then restores the game's switch.
// The hook is deliberately reference counted because dance and inspection can
// overlap while a scene is being torn down.
internal static class PerfectCullingVisibility
{
    // Resolve the optional culler by name. Do not keep compile-time type
    // anchors here because a missing culler must disable this bridge only,
    // instead of preventing the client assembly from loading.
    static readonly List<ModulePatch> patches = new();
    static Action<string> log;
    static int leases;
    static bool installed;
    static bool optionalAssembliesAttempted;

    internal static bool Active => leases > 0;

    internal static void Install(Action<string> report)
    {
        if (installed) return;
        log = report;
        TryEnable(new AutocullVisibilityPatch());
        TryEnable(new PerfectCullingPreCullPatch());
        TryEnable(new PerfectCullingOptimizedPreCullPatch());
        TryEnable(new PerfectCullingBeginCameraRenderingPatch());
        installed = patches.Count > 0;
        log?.Invoke(installed
            ? "PerfectCulling visibility bridge active"
            : "PerfectCulling visibility bridge unavailable");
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

    static void TryEnable(ModulePatch patch)
    {
        try { Enable(patch); }
        catch (Exception error)
        {
            try { patch.Disable(); } catch { }
            log?.Invoke(patch.GetType().Name + " unavailable: " + error.Message);
        }
    }

    static void DisablePatches()
    {
        for (int i = patches.Count - 1; i >= 0; --i)
            try { patches[i].Disable(); } catch { }
        patches.Clear();
    }

    static Type TypeOf(string name)
    {
        var type = AccessTools.TypeByName(name);
        if (type != null) return type;
        LoadOptionalAssemblies();
        return AccessTools.TypeByName(name);
    }

    static void LoadOptionalAssemblies()
    {
        if (optionalAssembliesAttempted) return;
        optionalAssembliesAttempted = true;
        try
        {
            var root = BepInEx.Paths.GameRootPath;
            if (string.IsNullOrWhiteSpace(root)) return;
            var interop = Path.Combine(root, "BepInEx", "interop");
            foreach (var name in new[] { "PerfectCulling.Shared.dll", "PerfectCulling.Core.dll", "PerfectCulling.Runtime.dll" })
            {
                var path = Path.Combine(interop, name);
                if (!File.Exists(path)) continue;
                try { Assembly.LoadFrom(path); } catch { }
            }
        }
        catch { }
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

    [IgnoreAutoPatch]
    sealed class PerfectCullingBeginCameraRenderingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var type = TypeOf("Koenigz.PerfectCulling.PerfectCullingCamera") ??
                       throw new InvalidOperationException("PerfectCullingCamera type missing");
            return AccessTools.Method(type, "OnBeginCameraRendering",
                       new[] { typeof(ScriptableRenderContext), typeof(Camera) }) ??
                   throw new InvalidOperationException("PerfectCullingCamera.OnBeginCameraRendering missing");
        }

        [PatchPrefix]
        static bool Prefix() => !Active;
    }
}
