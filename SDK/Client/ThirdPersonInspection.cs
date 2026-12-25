using System;
using System.Reflection;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using HarmonyLib;
using UnityEngine;
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ObjectCulling;
using SPTushonka.Reflection.Patching;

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
    Quaternion fixedRotation;
    Quaternion restoreRotation;
    bool active;
    bool staged;
    bool moved;
    int lastToggleFrame = -1;
    int lookFrame = -1;
    int stagedFrame = -1;
    Camera stagedCamera;
    CollectViewsPatch culling;
    readonly Plane[] managedPlanes = new Plane[6];
    Il2CppStructArray<Plane> cullPlanes;
    CullingView cullView;
    float nextLog;

    internal static bool Active => current?.active == true;

    [IgnoreAutoPatch]
    sealed class CollectViewsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(Culling), "CollectViews", Type.EmptyTypes);
        [PatchPostfix]
        static void Postfix() => current?.ApplyCulling();
    }

    [IgnoreAutoPatch]
    sealed class CullPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(CullingObjects), "Cull",
                new[] { typeof(Il2CppSystem.Collections.Generic.IReadOnlyList<CullingView>), typeof(int) });
        [PatchPrefix]
        static void Prefix() => current?.ApplyCulling();
        [PatchPostfix]
        static void Postfix() => current?.ForceAllVisible();
    }

    internal ThirdPersonInspection(ConfigEntry<KeyboardShortcut> shortcut, Func<int> mask, Action<string> log)
    {
        this.shortcut = shortcut;
        this.mask = mask;
        this.log = log;
    }

    internal void Tick()
    {
        if (!Application.isFocused)
        {
            if (active) Restore();
            return;
        }
        if (shortcut == null) return;
        var key = shortcut.Value.MainKey;
        // KeyboardShortcut.IsDown also validates modifiers. Pair it with the
        // Unity edge event instead of sampling GetKey, so a short V tap cannot
        // be lost when LateUpdate runs after the key has already been released.
        bool pressed = key != KeyCode.None && Input.GetKeyDown(key) && shortcut.Value.IsDown();
        if (pressed && Time.frameCount != lastToggleFrame && !TypingInGame())
        {
            lastToggleFrame = Time.frameCount;
            Toggle();
        }
        if (!active) return;

        var local = Singleton<GameWorld>.Instance?.MainPlayer;
        if (!Alive(local) || !local.PlayerBody || local.PlayerBody != body ||
            Busy(local) || local.PointOfView == EPointOfView.FreeCamera)
        {
            Restore();
            return;
        }
        player = local;
        LockPlayerFacing(local);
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
        restoreRotation = local.transform.rotation;
        fixedForward = camera.transform.forward;
        fixedForward.y = 0;
        if (fixedForward.sqrMagnitude < .0001f) fixedForward = Vector3.forward;
        fixedForward.Normalize();
        fixedRotation = local.transform.rotation;
        orbit.Start(Heading(camera.transform.rotation));
        active = true;
        current = this;
        try
        {
            var workshop = BridgePlugin.Workshop;
            if (workshop != null && !workshop.EnsureInspectionInput())
                throw new InvalidOperationException("检查相机输入补丁未就绪");
            EnableCulling();
            // Inspection can be entered before the overview has discovered a
            // role. Install the optional bridge here as well so PerfectCulling
            // cannot keep the old native frustum for the new camera.
            PerfectCullingVisibility.Install(log);
            PerfectCullingVisibility.Enter();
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
        // The native input bridge may clear the axis buffer after dispatch.
        // Keep direct WASD as a fallback so inspection movement remains
        // deterministic without taking ownership of EFT's movement commands.
        if (Mathf.Abs(x) < .001f)
            x = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
        if (Mathf.Abs(z) < .001f)
            z = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
        var direction = fixedForward * z + Vector3.Cross(Vector3.up, fixedForward) * x;
        if (direction.sqrMagnitude < .0001f) return;
        direction.Normalize();
        // This is intentionally a local transform move. It gives the artist a
        // deterministic inspection path without sending a teleport to SPT/Fika.
        local.transform.position += direction * (3.2f * Time.unscaledDeltaTime);
        moved = true;
    }

    void LockPlayerFacing(Player local)
    {
        if (!local || !active) return;
        // Mouse look belongs to Orbit. Keep the player root at the heading it
        // had when V was pressed so camera motion cannot rotate the actor.
        local.transform.rotation = fixedRotation;
    }

    internal void Stage(Camera camera)
    {
        if (!active || camera != CameraManager.Instance?.Camera || !camera.isActiveAndEnabled) return;
        if (lookFrame != Time.frameCount)
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 1f / 240f, .1f);
            orbit.Look(Input.GetAxisRaw("Mouse X") * 3.2f,
                Input.GetAxisRaw("Mouse Y") * 2.4f, dt);
            if (Mathf.Abs(Input.mouseScrollDelta.y) > .001f) orbit.Zoom(Input.mouseScrollDelta.y);
            lookFrame = Time.frameCount;
        }
        if (staged && stagedFrame == Time.frameCount && stagedCamera == camera) return;
        LockPlayerFacing(player);
        var pivot = player ? player.Position + Vector3.up * .93f : camera.transform.position;
        if (player?.PlayerBones?.Ribcage?.Original)
            pivot = player.PlayerBones.Ribcage.Original.position;
        // EFT keeps some body colliders under PlayerBody instead of the
        // Player root.  Ignore both hierarchies or the sphere cast can report
        // the actor's own chest as the first obstruction and collapse the
        // camera into the model.
        orbit.Stage(camera, pivot, mask?.Invoke() ?? 0, Time.unscaledDeltaTime,
            player ? player.transform : null, body ? body.transform : null,
            player?.PlayerBones?.HeadCameraCollider);
        staged = true;
        stagedFrame = Time.frameCount;
        stagedCamera = camera;
        ApplyCulling();
    }

    // Prepare the final camera before EFT's late culling work. The onPreCull
    // callback remains a safety correction for same-frame camera changes.
    internal void Prepare() => Stage(CameraManager.Instance?.Camera);

    void EnableCulling()
    {
        if (culling != null) return;
        try
        {
            var views = new CollectViewsPatch();
            views.Enable();
            if (!views.IsActive) throw new InvalidOperationException("CollectViews patch inactive");
            var cull = new CullPatch();
            cull.Enable();
            if (!cull.IsActive) throw new InvalidOperationException("Cull patch inactive");
            culling = views;
            cullingSecondary = cull;
            log?.Invoke("Third-person inspection culling synchronized");
        }
        catch (Exception error)
        {
            try { culling?.Disable(); } catch { }
            try { cullingSecondary?.Disable(); } catch { }
            culling = null;
            cullingSecondary = null;
            log?.Invoke("Third-person inspection culling fallback: " + error.Message);
        }
    }

    CullPatch cullingSecondary;

    void DisableCulling()
    {
        try { culling?.Disable(); } catch (Exception error) { log?.Invoke("Inspection culling cleanup: " + error.Message); }
        try { cullingSecondary?.Disable(); } catch (Exception error) { log?.Invoke("Inspection Cull cleanup: " + error.Message); }
        culling = null;
        cullingSecondary = null;
        cullView = null;
        cullPlanes = null;
    }

    // ObjectCulling applies the view result after collecting it. During
    // inspection the camera is local, so restore registered objects after
    // that native pass instead of retaining the player-facing visibility set.
    void ForceAllVisible()
    {
        if (!active) return;
        try { Culling.ForceEnable(true); }
        catch (Exception error) { log?.Invoke("Third-person inspection visibility restore failed: " + error.Message); }
    }

    void ApplyCulling()
    {
        if (!active || !staged || !stagedCamera) return;
        try
        {
            var camera = stagedCamera;
            GeometryUtility.CalculateFrustumPlanes(camera, managedPlanes);
            cullPlanes ??= new Il2CppStructArray<Plane>(6);
            for (int i = 0; i < cullPlanes.Length && i < managedPlanes.Length; ++i) cullPlanes[i] = managedPlanes[i];
            cullView ??= new CullingView(cullPlanes, camera.transform.position, true);
            cullView.Position = camera.transform.position;
            var views = Culling._views;
            if (views == null) return;
            views.Clear();
            views.Add(cullView);
        }
        catch (Exception error)
        {
            log?.Invoke("Third-person inspection culling update failed: " + error.Message);
            DisableCulling();
        }
    }

    internal void After(Camera camera)
    {
        if (staged && camera == CameraManager.Instance?.Camera) orbit.After(camera);
        staged = false;
        stagedCamera = null;
    }

    internal void Restore()
    {
        if (!active && current != this) return;
        orbit.Restore();
        var oldBody = body;
        var oldPlayer = player;
        active = staged = moved = false;
        lookFrame = stagedFrame = -1;
        stagedCamera = null;
        DisableCulling();
        PerfectCullingVisibility.Exit();
        player = null;
        body = null;
        if (current == this) current = null;
        BridgePlugin.Workshop?.ReleaseInspectionInput();
        if (oldBody && oldPlayer)
        {
            try { oldPlayer.transform.rotation = restoreRotation; }
            catch (Exception error) { log?.Invoke("Third-person inspection rotation restore failed: " + error.Message); }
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
        Vector2 smoothLook;
        Camera saved;
        Vector3 position;
        Quaternion rotation;
        readonly RaycastHit[] collisionHits = new RaycastHit[16];

        internal void Start(float facing)
        {
            Restore();
            yaw = Mathf.Repeat(facing + 180, 360);
            pitch = 8;
            distance = targetDistance = 3;
            smoothLook = Vector2.zero;
        }

        internal void Look(float x, float y, float dt)
        {
            var raw = new Vector2(x, y);
            float blend = 1f - Mathf.Exp(-24f * Mathf.Clamp(dt, 1f / 240f, .1f));
            smoothLook = Vector2.Lerp(smoothLook, raw, blend);
            yaw = Mathf.Repeat(yaw + smoothLook.x, 360);
            pitch = Mathf.Clamp(pitch - smoothLook.y, -35, 65);
        }

        internal void Zoom(float wheel) => targetDistance = Mathf.Clamp(targetDistance * Mathf.Exp(-.155f * wheel), .8f, 8);

        internal void Stage(Camera camera, Vector3 pivot, int mask, float dt,
            Transform ignored, Transform ignoredSecondary, Collider headCollider)
        {
            Restore();
            var rot = Quaternion.Euler(pitch, yaw, 0);
            distance = Mathf.Lerp(distance, targetDistance, 1 - Mathf.Exp(-12 * Mathf.Max(0, dt)));
            float radius = Mathf.Max(.14f, camera.nearClipPlane * 1.15f);
            var desired = pivot + rot * Vector3.back * distance;
            var resolved = ResolveCollision(pivot, desired, radius, mask, ignored, ignoredSecondary, headCollider);
            saved = camera;
            var transform = camera.transform;
            position = transform.position;
            rotation = transform.rotation;
            transform.SetPositionAndRotation(resolved, rot);
        }

        Vector3 ResolveCollision(Vector3 from, Vector3 to, float radius, int mask,
            Transform ignored, Transform ignoredSecondary, Collider headCollider)
        {
            if (mask == 0) return to;
            var position = from;
            for (int i = 0; i < 3; ++i)
            {
                var move = to - position;
                float length = move.magnitude;
                if (length < .00001f) break;
                var direction = move / length;
                int count = Physics.SphereCastNonAlloc(position, radius, direction, collisionHits,
                    length, mask, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                RaycastHit hit = default;
                float nearest = float.PositiveInfinity;
                for (int j = 0; j < count; ++j)
                {
                    var candidate = collisionHits[j];
                    var collider = candidate.collider;
                    if (!collider) continue;
                    var owner = collider.transform;
                    bool own = ignored && (owner == ignored || owner.IsChildOf(ignored) ||
                                           ignored.IsChildOf(owner));
                    bool ownBody = ignoredSecondary && (owner == ignoredSecondary ||
                                                        owner.IsChildOf(ignoredSecondary) ||
                                                        ignoredSecondary.IsChildOf(owner));
                    if (own || ownBody) continue;
                    if (candidate.distance < nearest)
                    {
                        nearest = candidate.distance;
                        hit = candidate;
                        blocked = true;
                    }
                }
                if (!blocked) return to;
                position += direction * Mathf.Max(0, hit.distance - .02f);
                var rest = to - position;
                to = position + Vector3.ProjectOnPlane(rest, hit.normal);
            }
            return KeepHeadOutside(from, position, headCollider);
        }

        static Vector3 KeepHeadOutside(Vector3 pivot, Vector3 camera, Collider head)
        {
            if (!head || !head.enabled || !head.gameObject.activeInHierarchy || !head.bounds.Contains(camera))
                return camera;
            var bounds = head.bounds;
            var direction = camera - pivot;
            if (direction.sqrMagnitude < .0001f) direction = -head.transform.forward;
            direction.Normalize();
            float radius = Mathf.Max(.12f, Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)) * 1.12f);
            float along = Vector3.Dot(bounds.center - pivot, direction) + radius;
            float distance = Vector3.Distance(pivot, camera);
            return pivot + direction * Mathf.Max(distance + .04f, along);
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

