using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Screens;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.EventSystems;
using Commands = Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand>;
using Controller = EFT.UI.InventoryScreen.InventoryScreenController;
using NativeTask = Il2CppSystem.Threading.Tasks.Task;
using Position = Il2CppSystem.Nullable<UnityEngine.Vector3>;

namespace CharacterBridge;

// SPT owns patch installation. Keep each callback on its concrete patch type
// so ModulePatch.Disable removes just that callback, even for shared targets.
// Input, clothing, preview and optional body adjustment have separate lifetimes.
internal sealed class ClientPatches(Action<string> log) : IDisposable
{
    readonly List<ModulePatch> active = new();

    internal void Enable(ModulePatch patch)
    {
        try
        {
            patch.Enable();
            if (!patch.IsActive) throw new InvalidOperationException(patch.GetType().Name + " inactive");
            active.Add(patch);
        }
        catch
        {
            if (patch.TargetMethod != null) Release(patch);
            throw;
        }
    }

    void Release(ModulePatch patch)
    {
        try { patch.Disable(); }
        catch (Exception error) { log("Patch cleanup " + patch.GetType().Name + ": " + error); }
    }

    public void Dispose()
    {
        for (int i = active.Count - 1; i >= 0; --i) Release(active[i]);
        active.Clear();
    }
}

internal sealed partial class OverviewRuntime
{
    [IgnoreAutoPatch]
    sealed class BridgeSkinAppliedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(Diz.Skinning.Skin), "ApplySkin", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(Diz.Skinning.Skin __instance) => Applied(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeIconVersionPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerIconRequest), "GetHashSum", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(PlayerIconRequest __instance, ref int __result) => VersionIcon(__instance, ref __result);
    }

    [IgnoreAutoPatch]
    sealed class BridgeWeaponStartPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(MenuPlayerPoser), "OnWeaponOperationStart", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(MenuPlayerPoser __instance) => Operation(__instance, true);
    }

    [IgnoreAutoPatch]
    sealed class BridgeWeaponEndPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(MenuPlayerPoser), "OnWeaponOperationEnd", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(MenuPlayerPoser __instance) => Operation(__instance, false);
    }

    [IgnoreAutoPatch]
    sealed class BridgeWeaponIdlePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(MenuPlayerPoser), "OnWeaponIdleStart", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(MenuPlayerPoser __instance) => Operation(__instance, false);
    }

    static void Operation(MenuPlayerPoser poser, bool moving)
    {
        var current = listener;
        if (current == null || current.mainThread != Environment.CurrentManagedThreadId || !poser) return;
        try { current.rendering.Workshop?.PreviewOperation(poser, moving); }
        catch (Exception e) { current.log("Preview weapon event skipped: " + e.Message); }
    }

    [IgnoreAutoPatch]
    sealed class BridgeModelReadyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerModelView), "OnLoadingCompleted", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(PlayerModelView __instance) => ViewReady(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeCameraSetupPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(CameraImage), "SetupPreCull", [typeof(Camera)]);
        [PatchPostfix]
        static void Postfix(CameraImage __instance, Camera __0) => LensCamera(__instance, __0);
    }

    [IgnoreAutoPatch]
    sealed class BridgeCameraReleasePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(CameraImage), "CleanUp", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(CameraImage __instance) => ReleaseCamera(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeSkinChangedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerBody), "SetSkin",
                [typeof(Il2CppSystem.Collections.Generic.KeyValuePair<EBodyModelPart, ResourceKey>), typeof(Diz.Skinning.Skeleton), typeof(bool)]);
        [PatchPostfix]
        static void Postfix(PlayerBody __instance) => BodyChanged(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeViewChangePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerBody), "UpdatePlayerRenders",
                [typeof(EPointOfView), typeof(EPlayerSide)]);
        [PatchPostfix]
        static void Postfix(PlayerBody __instance) => ViewChanged(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgePlayerDeathPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(Player), "OnDead", [typeof(EDamageType)]);
        [PatchPostfix]
        static void Postfix() => PlayerEnded();
    }

    [IgnoreAutoPatch]
    sealed class BridgeBodyReleasePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerBody), "Dispose", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(PlayerBody __instance) => BodyEnded(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeWorldReleasePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(GameWorld), "Dispose", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(GameWorld __instance) => WorldEnded(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeDeathResetPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(Player), "OnDead", [typeof(EDamageType)]);
        [PatchPrefix]
        static void Prefix(Player __instance) => BeforeBodyRelease(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeDisposeResetPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(Player), "Dispose", Type.EmptyTypes);
        [PatchPrefix]
        static void Prefix(Player __instance) => BeforeBodyRelease(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeBodyCenterPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(BodyPartCollider), "get_RealCenter", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(BodyPartCollider __instance, ref Vector3 __result) => ScaledCenter(__instance, ref __result);
    }
}

internal sealed partial class WorkshopRuntime
{
    [IgnoreAutoPatch]
    sealed class BridgeCommandsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(InputPreset), "UpdateInput",
                [typeof(Commands), typeof(Il2CppStructArray<float>), typeof(float)]);
        [PatchPostfix]
        static void Postfix(Commands __0, Il2CppStructArray<float> __1) => Capture(__0, __1);
    }

    [IgnoreAutoPatch]
    sealed class BridgeCursorPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(EFT.InputSystem.InputManager), "Update", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix(EFT.InputSystem.InputManager __instance) => ShowCursor(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeCanvasInputPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(StandaloneInputModule), "Process", Type.EmptyTypes);
        [PatchPrefix]
        static bool Prefix() => AllowUI();
    }

    [IgnoreAutoPatch]
    sealed class BridgePointerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(EventSystem), "IsPointerOverGameObject", [typeof(int)]);
        [PatchPostfix]
        static void Postfix(EventSystem __instance, int __0, ref bool __result) => Hover(__instance, __0, ref __result);
    }

    [IgnoreAutoPatch]
    sealed class BridgeInventoryOpenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(InventoryScreen), "Show", [typeof(Controller)]);
        [PatchPostfix]
        static void Postfix(InventoryScreen __instance, Controller __0) => InventoryOpened(__instance, __0);
    }

    [IgnoreAutoPatch]
    sealed class BridgeInventoryClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(InventoryScreen), "Close", Type.EmptyTypes);
        [PatchPrefix]
        static void Prefix(InventoryScreen __instance) => InventoryClosed(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgeModelOpenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerModelView), "Show",
                [typeof(PlayerVisualRepresentation), typeof(InventoryController), typeof(Il2CppSystem.Action), typeof(float), typeof(Position), typeof(bool)]);
        [PatchPostfix]
        static void Postfix(PlayerModelView __instance, PlayerVisualRepresentation __0, InventoryController __1,
            Il2CppSystem.Action __2, float __3, Position __4, bool __5, NativeTask __result) =>
            ViewShown(__instance, __0, __1, __2, __3, __4, __5, __result);
    }

    [IgnoreAutoPatch]
    sealed class BridgeModelClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerModelView), "Close", Type.EmptyTypes);
        [PatchPrefix]
        static void Prefix(PlayerModelView __instance) => ViewClosed(__instance);
    }

    [IgnoreAutoPatch]
    sealed class BridgePhrasePathPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(InGameBundles), "TakePhrasePath", [typeof(string)]);
        [PatchPrefix]
        static bool Prefix(string __0, ref string __result) => ResolveVoice(__0, ref __result);
    }

    [IgnoreAutoPatch]
    sealed class BridgeUndressPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(PlayerBody.SlotView), "DestroyCurrentModel", Type.EmptyTypes);
        [PatchPrefix]
        static void Prefix(PlayerBody.SlotView __instance) => BeforeUndress(__instance);
    }
}
