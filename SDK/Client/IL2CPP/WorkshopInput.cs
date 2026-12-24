using System;
using EFT;
using EFT.InputSystem;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using Commands = Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand>;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    static WorkshopRuntime active;
    ClientPatches input;
    bool Blocks => opened || blockedClick || closedFrame >= 0 && closedFrame == Time.frameCount;

    void Attach()
    {
        if (input != null) return;
        input = new ClientPatches(log);
        try
        {
            // In 5.0 the callers inline InputManager.DispatchInput. Filter
            // the populated command buffers before either delivery path.
            input.Enable(new BridgeCommandsPatch());
            input.Enable(new BridgeCursorPatch());
            input.Enable(new BridgeCanvasInputPatch());
            input.Enable(new BridgePointerPatch());
            active = this;
            log("Workshop input ready");
        }
        catch { Detach(); throw; }
    }

    void Detach()
    {
        if (active == this) active = null;
        var hooks = input;
        input = null;
        hooks?.Dispose();
    }

    internal bool EnsureInspectionInput()
    {
        if (input != null) return true;
        if (inputFault) return false;
        try
        {
            Attach();
            return true;
        }
        catch (Exception error)
        {
            log("Inspection input unavailable: " + error.Message);
            return false;
        }
    }

    internal void ReleaseInspectionInput()
    {
        if (stage == null && input != null) Detach();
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
        if (studio == null) return true;
        if (!studio.Blocks) return studio.stage?.OwnsCursor != true;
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
    readonly System.Collections.Generic.List<ECommand> commands = new(16);
    readonly float[] look = new float[Math.Max(6, Math.Max(Math.Max((int)EAxis.TurnY, (int)EAxis.LookY),
        Math.Max((int)EAxis.TurnX, (int)EAxis.LookX)) + 1)];

    bool CapturePerformance(Commands source, Il2CppStructArray<float> axes)
    {
        var provider = stage;
        if (provider == null || !performanceEnabled) return false;
        if (!provider.Active) return provider.Capture(null, null);
        commands.Clear();
        if (source != null) for (int i = 0, count = source.Count; i < count; ++i) commands.Add(source[i]);
        int n = axes == null ? 0 : Math.Min(axes.Length, look.Length);
        for (int i = 0; i < n; ++i) look[i] = axes[i];
        Array.Clear(look, n, look.Length - n);
        return provider.Capture(commands, look);
    }
    static void Capture(Commands __0, Il2CppStructArray<float> __1)
    {
        var studio = active;
        if (studio == null) return;
        try
        {
            bool inspection = ThirdPersonInspection.Active;
            if (inspection) SuppressInspectionLook(__1);
            if (!inspection && !studio.Blocks && !studio.CapturePerformance(__0, __1)) return;
            if (!inspection && studio.Blocks) return;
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

    static void SuppressInspectionLook(Il2CppStructArray<float> axes)
    {
        if (axes == null) return;
        int turnX = (int)EAxis.TurnX, turnY = (int)EAxis.TurnY;
        int lookX = (int)EAxis.LookX, lookY = (int)EAxis.LookY;
        if (turnX >= 0 && turnX < axes.Length) axes[turnX] = 0;
        if (turnY >= 0 && turnY < axes.Length) axes[turnY] = 0;
        if (lookX >= 0 && lookX < axes.Length) axes[lookX] = 0;
        if (lookY >= 0 && lookY < axes.Length) axes[lookY] = 0;
    }

    internal static bool ReleaseEdge(ECommand command) =>
        command is ECommand.VaultingEnd or ECommand.EndSprinting;

    static void ShowCursor(EFT.InputSystem.InputManager __instance)
    {
        if (active?.Blocks == true || active?.stage?.OwnsCursor == true) __instance._shouldLockCursor = ECursorResult.ShowCursor;
    }
}
