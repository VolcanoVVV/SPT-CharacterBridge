using System;
using EFT;
using EFT.InputSystem;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using Commands = Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand>;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    static WorkshopRuntime active;
    Harmony input;
    bool Blocks => opened || blockedClick || closedFrame >= 0 && closedFrame == Time.frameCount;

    void Attach()
    {
        if (input != null) return;
        input = new Harmony("com.volcano.characterbridge.workshop");
        try
        {
            // In 5.0 the callers inline InputManager.DispatchInput. Filter
            // the populated command buffers before either delivery path.
            var update = AccessTools.DeclaredMethod(typeof(InputPreset), "UpdateInput",
                new[] { typeof(Commands), typeof(Il2CppStructArray<float>), typeof(float) })
                ?? throw new MissingMethodException("InputPreset.UpdateInput");
            input.Patch(update, postfix: Hook(nameof(Capture)));
            input.Patch(AccessTools.DeclaredMethod(typeof(EFT.InputSystem.InputManager), "Update", Type.EmptyTypes),
                postfix: Hook(nameof(ShowCursor)));
            input.Patch(AccessTools.DeclaredMethod(typeof(StandaloneInputModule), "Process", Type.EmptyTypes),
                prefix: Hook(nameof(AllowUI)));
            input.Patch(AccessTools.DeclaredMethod(typeof(EventSystem), "IsPointerOverGameObject", new[] { typeof(int) }),
                postfix: Hook(nameof(Hover)));
            active = this;
            log("Workshop input ready");
        }
        catch { Detach(); throw; }
    }

    static HarmonyMethod Hook(string name) => new(typeof(WorkshopRuntime), name);

    void Detach()
    {
        if (active == this) active = null;
        var hooks = input;
        input = null;
        try { hooks?.UnpatchSelf(); }
        catch (Exception e) { log("Workshop input cleanup: " + e.Message); }
    }

    bool OwnsPointer()
    {
        if (!opened || !Application.isFocused) return true;
        if (pointer.TryRead(Time.frameCount, out bool taken)) return taken;
        var world = Comfort.Common.Singleton<GameWorld>.Instance;
        var player = world ? world.MainPlayer : null;
        bool modal = StudioPointer.Modal(panel.AllowBackground, player, player && player.IsInventoryOpened, !world);
        int held = 0, pressed = 0, released = 0;
        for (int i = 0; i < 3; ++i)
        {
            if (Input.GetMouseButton(i)) held |= 1 << i;
            if (Input.GetMouseButtonDown(i)) pressed |= 1 << i;
            if (Input.GetMouseButtonUp(i)) released |= 1 << i;
        }
        if (panel.Capturing && ((pressed & 1) != 0 || ((held | released) & 1) == 0)) panel.EndPointerDrag();
        Vector2 point = Input.mousePosition;
        point.y = Screen.height - point.y;
        return pointer.Blocks(Time.frameCount, panel.Capturing || panel.Contains(point), held, pressed, released, modal);
    }

    static bool AllowUI()
    {
        var studio = active;
        if (studio == null || !studio.Blocks) return true;
        try
        {
            if (studio.OwnsPointer()) return false;
            return !studio.panel.Typing || !Input.anyKey || Input.GetMouseButton(0) ||
                Input.GetMouseButton(1) || Input.GetMouseButton(2);
        }
        catch (Exception e) { studio.Fault(e); return true; }
    }

    static void Hover(EventSystem __instance, int __0, ref bool __result)
    {
        var studio = active;
        if (__0 != -1 || studio == null || !studio.opened) return;
        try
        {
            if (studio.OwnsPointer()) __result = true;
            else if (Input.GetMouseButtonDown(0) && __instance == EventSystem.current)
                __result = studio.hits.OnPress(__instance, Input.mousePosition, __result);
        }
        catch (Exception e) { studio.Fault(e); }
    }

    // IL2CPP receives native collection wrappers. Filter in place without
    // allocating a managed List/float[] or replacing the game's buffers.
    bool observedCapture;
    static void Capture(Commands __0, Il2CppStructArray<float> __1)
    {
        var studio = active;
        if (studio == null || !studio.Blocks) return;
        try
        {
            if (__0 != null)
                for (int i = __0.Count - 1; i >= 0; --i)
                    if (!ReleaseEdge(__0[i])) __0.RemoveAt(i);
            if (__1 != null) for (int i = 0; i < __1.Length; ++i) __1[i] = 0;
            if (!studio.observedCapture)
            {
                studio.observedCapture = true;
                studio.log("Workshop native input captured");
            }
        }
        catch (Exception e) { studio.Fault(e); }
    }

    internal static bool ReleaseEdge(ECommand command) =>
        command is ECommand.VaultingEnd or ECommand.EndSprinting;

    static void ShowCursor(EFT.InputSystem.InputManager __instance)
    {
        if (active?.Blocks == true) __instance._shouldLockCursor = ECursorResult.ShowCursor;
    }
}
