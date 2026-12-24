using System;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using UnityEngine;
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;

namespace CharacterBridge {

// A local render-only inspection camera. It deliberately does not use the
// Freecam API or change the network POV state. The native body render route is
// switched for the duration so CharacterBridge can show its external rig while
// the camera is staged only for the active game camera.
internal sealed class ThirdPersonInspection
{
    static ThirdPersonInspection current;
    readonly ConfigEntry<KeyboardShortcut> shortcut;
    readonly Func<int> mask;
    readonly Action<string> log;
    readonly Orbit orbit = new Orbit();
    Player player;
    PlayerBody body;
    EPointOfView previous;
    Vector3 fixedForward;
    bool active;
    bool staged;
    bool moved;
    float nextLog;

    internal static bool Active => current?.active == true;

    internal ThirdPersonInspection(ConfigEntry<KeyboardShortcut> shortcut, Func<int> mask, Action<string> log)
    {
        this.shortcut = shortcut;
        this.mask = mask;
        this.log = log;
    }

    internal void Tick()
    {
        if (!Application.isFocused || shortcut == null) return;
        bool pressed = Input.GetKeyDown(shortcut.Value.MainKey) && shortcut.Value.IsDown();
        if (pressed && !TypingInGame()) Toggle();
        if (!active) return;

        var local = Singleton<GameWorld>.Instance?.MainPlayer;
        if (!Alive(local) || !local.PlayerBody || local.PlayerBody != body ||
            Busy(local) || local.PointOfView == EPointOfView.FreeCamera)
        {
            Restore();
            return;
        }
        player = local;
        Move(local);

        float now = Time.unscaledTime;
        if (now >= nextLog)
        {
            nextLog = now + 2f;
            log?.Invoke($"Third-person inspection active heading={Mathf.Atan2(fixedForward.x, fixedForward.z) * Mathf.Rad2Deg:F1} moved={moved}");
        }
    }

    void Toggle()
    {
        if (active) { Restore(); return; }
        var local = Singleton<GameWorld>.Instance?.MainPlayer;
        var camera = CameraManager.Instance?.Camera;
        if (!Alive(local) || !local.PlayerBody || !camera ||
            Busy(local) || BridgePlugin.Workshop?.stage?.Observing == true ||
            local.PointOfView == EPointOfView.FreeCamera) return;
        player = local;
        body = local.PlayerBody;
        previous = body.PointOfView.Value;
        fixedForward = camera.transform.forward;
        fixedForward.y = 0;
        if (fixedForward.sqrMagnitude < .0001f) fixedForward = Vector3.forward;
        fixedForward.Normalize();
        orbit.Start(Heading(camera.transform.rotation));
        active = true;
        current = this;
        try
        {
            // This is the same native render transition used by EFT's own
            // third-person switch. It only changes the local presentation.
            body.UpdatePlayerRenders(EPointOfView.ThirdPerson, local.Side);
            log?.Invoke("Third-person inspection enabled");
        }
        catch (Exception error)
        {
            Fault(error);
        }
    }

    void Move(Player local)
    {
        float x = Input.GetAxisRaw("Horizontal");
        float z = Input.GetAxisRaw("Vertical");
        var direction = fixedForward * z + Vector3.Cross(Vector3.up, fixedForward) * x;
        if (direction.sqrMagnitude < .0001f) return;
        direction.Normalize();
        // This is intentionally a local transform move. It gives the artist a
        // deterministic inspection path without sending a teleport to SPT/Fika.
        local.transform.position += direction * (3.2f * Time.unscaledDeltaTime);
        moved = true;
    }

    internal void Stage(Camera camera)
    {
        if (!active || camera != CameraManager.Instance?.Camera || !camera.isActiveAndEnabled) return;
        if (Input.GetMouseButton(1))
            orbit.Look(Input.GetAxis("Mouse X") * 3.2f, Input.GetAxis("Mouse Y") * 2.4f);
        if (Mathf.Abs(Input.mouseScrollDelta.y) > .001f) orbit.Zoom(Input.mouseScrollDelta.y);
        var pivot = player ? player.Position + Vector3.up * .93f : camera.transform.position;
        orbit.Stage(camera, pivot, mask?.Invoke() ?? 0, Time.unscaledDeltaTime); staged = true;
    }

    internal void After(Camera camera)
    {
        if (staged && camera == CameraManager.Instance?.Camera) orbit.After(camera);
        staged = false;
    }

    internal void Restore()
    {
        if (!active && current != this) return;
        orbit.Restore();
        var oldBody = body;
        var oldPlayer = player;
        active = staged = moved = false;
        player = null;
        body = null;
        if (current == this) current = null;
        if (oldBody && oldPlayer)
        {
            try { oldBody.UpdatePlayerRenders(previous, oldPlayer.Side); }
            catch (Exception error) { log?.Invoke("Third-person inspection restore failed: " + error.Message); }
        }
    }

    internal void Fault(Exception error)
    {
        log?.Invoke("Third-person inspection disabled: " + error.Message);
        Restore();
    }

    static bool Alive(Player p) => p && p.HealthController?.IsAlive == true;
    static bool TypingInGame()
    {
        var system = UnityEngine.EventSystems.EventSystem.current;
        var obj = system ? system.currentSelectedGameObject : null;
        return obj && (obj.GetComponent("TMP_InputField") || obj.GetComponent("InputField"));
    }
    static bool Busy(Player p)
    {
        if (!p || p.IsInventoryOpened || p.HandsController?.IsAiming == true || p.IsSprintEnabled) return true;
        return p.MovementContext != null && p.MovementContext.PlayerAnimatorGetIsVaulting();
    }

    static float Heading(Quaternion view)
    {
        var forward = view * Vector3.forward;
        if (forward.x * forward.x + forward.z * forward.z < .000001f)
        {
            var right = view * Vector3.right;
            forward = new Vector3(-right.z, 0, right.x);
        }
        return Mathf.Repeat(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 360);
    }

    sealed class Orbit
    {
        float yaw, pitch, distance = 3, targetDistance = 3;
        Camera saved;
        Vector3 position;
        Quaternion rotation;

        internal void Start(float facing)
        {
            Restore();
            yaw = Mathf.Repeat(facing + 180, 360);
            pitch = 8;
            distance = targetDistance = 3;
        }

        internal void Look(float x, float y)
        {
            yaw = Mathf.Repeat(yaw + x, 360);
            pitch = Mathf.Clamp(pitch - y, -35, 65);
        }

        internal void Zoom(float wheel) => targetDistance = Mathf.Clamp(targetDistance * Mathf.Exp(-.155f * wheel), .8f, 8);

        internal void Stage(Camera camera, Vector3 pivot, int mask, float dt)
        {
            Restore();
            var rot = Quaternion.Euler(pitch, yaw, 0);
            distance = Mathf.Lerp(distance, targetDistance, 1 - Mathf.Exp(-12 * Mathf.Max(0, dt)));
            float radius = Mathf.Max(.14f, camera.nearClipPlane * 1.15f);
            if (Physics.SphereCast(pivot, radius, rot * Vector3.back, out var hit, distance, mask, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(.35f, hit.distance - .08f);
            saved = camera;
            var transform = camera.transform;
            position = transform.position;
            rotation = transform.rotation;
            transform.SetPositionAndRotation(pivot + rot * Vector3.back * distance, rot);
        }

        internal void After(Camera camera)
        {
            if (saved == camera) Restore();
        }

        internal void Restore()
        {
            var camera = saved;
            saved = null;
            if (!camera) return;
            camera.transform.SetPositionAndRotation(position, rotation);
        }
    }
}
}

