using System;
using System.Collections.Generic;
using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace CharacterBridge;

// Only the offline, verified player's body root can be resized. Keep the
// display rig alive when the controller, collider or camera check rejects it.
internal sealed partial class OverviewRuntime
{
    internal const string VisualMode = "纯外观", ViewMode = "视角跟随", BodyMode = "完整身体";
    bool centerReady, attempted, blockedNetwork, liftFailed, resetWarning;
    readonly Dictionary<Rig, FitState> fitsByRig = new();
    readonly Dictionary<BodyPartCollider, NativeSize> centers = new();
    Il2CppReferenceArray<Collider> clearance;
    readonly ViewLift viewLift = new();
    Camera liftedCamera;
    int occlusionMask;

    void HookBodies()
    {
        if (attempted) return;
        attempted = true;
        try
        {
            blockedNetwork = OptionalPlugins.RequiresBodySync;
            if (blockedNetwork) return;
            clearance = new Il2CppReferenceArray<Collider>(64);
            bodyHooks = new ClientPatches(log);
            bodyHooks.Enable(new BridgeDeathResetPatch());
            bodyHooks.Enable(new BridgeDisposeResetPatch());
            bodyHooks.Enable(new BridgeBodyCenterPatch());
            centerReady = true;
        }
        catch (Exception e)
        {
            bodyHooks?.Dispose();
            bodyHooks = null;
            log("Native sizing unavailable: " + e);
        }
    }
    static void BeforeBodyRelease(Player __instance)
    {
        var self = listener;
        if (self == null || self.mainThread != Environment.CurrentManagedThreadId) return;
        foreach (var pair in self.fitsByRig) if (pair.Value.actor == __instance)
        {
            pair.Value.ended = true;
            try { self.RestoreLift(); }
            finally { self.ResetBody(pair.Value, pair.Key); }
        }
    }
    static void ScaledCenter(BodyPartCollider __instance, ref Vector3 __result)
    {
        var self = listener;
        if (self != null && self.mainThread == Environment.CurrentManagedThreadId &&
           self.centers.TryGetValue(__instance, out var fit) && fit.Ratio != 1 && __instance.Collider)
            __result = BodySize.Center(__instance.Collider.transform, __result, fit.Ratio);
    }
    sealed class FitState
    {
        public Player actor;
        public NativeSize native;
        public readonly List<BodyPartCollider> mapped = new();
        public string status;
        public float view = 1, nextCheck, nextResizeCheck;
        public bool blocked, failed, ended;
    }
    void RemoveBody(Rig r)
    {
        if (fitsByRig.Remove(r, out var s)) ResetBody(s, r);
    }
    void StopBodies()
    {
        try { RestoreLift(); }
        finally
        {
            foreach (var pair in fitsByRig) ResetBody(pair.Value, pair.Key);
            fitsByRig.Clear();
            centers.Clear();
        }
    }
    bool CanResize(Rig rig, float size)
    {
        if (rendering.Body != BodyMode || !fitsByRig.TryGetValue(rig, out var state) ||
            state.ended || !state.actor || state.mapped.Count == 0 || state.native == null ||
            size <= rig.Size || state.failed) return true;
        if (Time.unscaledTime < state.nextResizeCheck) return false;
        try
        {
            if (Room(state.actor, state.native, size * rig.Stature)) return true;
            state.nextResizeCheck = Time.unscaledTime + .35f;
            BodyStatus(state, rig, "pending-clearance");
        }
        catch (Exception error)
        {
            state.failed = true;
            ResetBody(state, rig);
            log("Resize check failed: " + error.Message);
        }
        return false;
    }
    void TickBody(Rig rig)
    {
        var mode = rendering.Body;
        if (mode != BodyMode && mode != ViewMode) { RemoveBody(rig); return; }
        var actor = players.Actor(rig.Drivers[0]);
        if (!actor) { RemoveBody(rig); return; }
        if (fitsByRig.TryGetValue(rig, out var state) && state.actor != actor)
        {
            RemoveBody(rig); state = null;
        }
        if (state == null) fitsByRig.Add(rig, state = new FitState { actor = actor });
        if (state.ended) return;
        try
        {
            if (mode == ViewMode)
            {
                if (state.native != null) ResetBody(state, rig);
                state.failed = false;
                state.view = BodySize.Supported(rig.BodyRatio) ? rig.BodyRatio : 1;
                BodyStatus(state, rig, "view");
                return;
            }
            HookBodies();
            var reason = blockedNetwork ? "network-disabled" : InspectBody(rig, state);
            if (reason == null) ApplyBody(rig, state);
            else
            {
                if (state.native != null && (state.mapped.Count != 0 || reason != "clearance")) ResetBody(state, rig);
                BodyStatus(state, rig, reason);
            }
        }
        catch (Exception error)
        {
            state.failed = true;
            ResetBody(state, rig);
            log("Body sizing restored " + rig.P.id + ": " + error);
        }
    }
    static void InvalidateAim(Player p)
    {
        if (!p || p.MainParts == null) return;
        foreach (var part in p.MainParts.Values) if (part != null) part._posCachedForFrame = -1;
    }
    void ResetBody(FitState s, Rig r)
    {
        // Never propagate a destroyed player or a stripped physics call through
        // a native death/dispose hook. Other owners must still be restored.
        try { ReleaseSize(s); }
        catch (Exception error)
        {
            if (!resetWarning) log("Native sizing cleanup: " + error);
            resetWarning = true;
        }
        finally
        {
            s.native = null;
            s.view = 1;
            r.SetHostRatio(1);
        }
    }
    void ReleaseSize(FitState s)
    {
        bool applied = s.native != null && s.native.Ratio != 1;
        foreach (var key in s.mapped) centers.Remove(key);
        s.mapped.Clear();
        s.native?.Dispose();
        if (applied) InvalidateAim(s.actor);
    }
    void BodyStatus(FitState s, Rig r, string status)
    {
        if (status == s.status) return;
        s.status = status;
        log($"BodyFit role={r.P.id} size={r.Size:F3} height={r.BodyRatio:F4} native={r.HostRatio:F4} local={s.actor && s.actor.IsYourPlayer} zones={s.mapped.Count} state={status}");
    }
    // The original movement controller handles crouch, prone and step sizes in
    // local space. Verify its world capsule once the root has actually changed.
    static bool MotorAligned(Player p, float k)
    {
        var cc = p.CharacterController;
        if (cc == null) return false;
        if (!cc.isEnabled) return true;
        var box = cc.bounds;
        return box.size.y < .001f || Mathf.Abs(box.size.y - Mathf.Max(cc.height, 2 * cc.radius) * k) < .045f;
    }
    bool Room(Player actor, NativeSize fit, float k)
    {
        var cc = actor.CharacterController;
        if (cc == null) return false;
        if (k <= fit.Ratio + .0001f || !cc.isEnabled) return true;
        var bounds = cc.bounds;
        if (bounds.size.y < .001f) return true;
        var foot = fit.Root.position;
        var center = foot + (bounds.center - foot) * (k / fit.Ratio);
        float radius = Mathf.Max(.035f, cc.radius * k - .015f);
        var along = Vector3.up * Mathf.Max(0, (cc.height * .5f - cc.radius) * k);
        int count = Physics.OverlapCapsuleNonAlloc(center - along + Vector3.up * .025f, center + along, radius, clearance, occlusionMask, QueryTriggerInteraction.Ignore);
        if (count == clearance.Length) return false;
        for (int j = 0; j < count; j++)
        {
            var col = clearance[j];
            if (col && !fit.Includes(col.transform) && col.bounds.max.y > bounds.min.y + .06f) return false;
        }
        return true;
    }
    // Never enable partial coverage. Verify all native body and plate colliders,
    // including inactive plates that become active after changing equipment.
    string InspectBody(Rig r, FitState s)
    {
        var p = s.actor; var bones = p.PlayerBones;
        if (s.failed) return "controller-rejected";
        if (!centerReady || !BodySize.Supported(r.BodyRatio)) return "unsupported";
        if (bones == null || bones.BodyTransform == null || !bones.BodyTransform.Original || bones.Head == null || !bones.Head.Original) return "no-skeleton";
        if (bones.BodyTransform.UseImitation || bones.Head.UseImitation || p.Spirit != null && p.Spirit.IsActive) return "imitation";
        var root = bones.BodyTransform.Original;
        var fit = s.native ?? (s.native = new NativeSize(root));
        if (root != fit.Root || !fit.CanApply(r.BodyRatio) || !fit.Includes(r.Anchor) || !fit.Includes(bones.Head.Original)) return "foreign-root";
        if (bones.HeadCameraCollider && !fit.Includes(bones.HeadCameraCollider.transform)) return "split-head";
        if (p.IsYourPlayer)
        {
            if (!fit.Includes(p.CameraPosition) || !p.CameraContainer || !fit.Includes(p.CameraContainer.transform)) return "split-camera";
            var spring = p.ProceduralWeaponAnimation?.HandsContainer;
            if (spring != null && spring.WeaponRoot && !fit.Includes(spring.WeaponRoot)) return "split-weapon";
        }
        var parts = bones.BodyPartColliders; var plates = bones.ArmorPlateColliders;
        if (parts == null || parts.Length == 0 || plates == null || plates.Length == 0) return "missing-zones";
        int flags = 0, index = 0;
        bool Member(BodyPartCollider part)
        {
            if (!part || !part.Collider || !fit.Includes(part.Collider.transform) || !fit.Includes(part.transform)) return false;
            if (s.mapped.Count > 0 && (index >= s.mapped.Count || s.mapped[index] != part)) return false;
            index++; return true;
        }
        foreach (var part in parts)
        {
            if (!Member(part)) return "split-zone";
            flags |= 1 << (int)part.BodyPartType;
        }
        if ((flags & 127) != 127) return "incomplete-body";
        foreach (var plate in plates) if (!Member(plate)) return "split-plate";
        if (s.mapped.Count != 0 && index != s.mapped.Count) return "zone-change";
        if (!MotorAligned(p, fit.Ratio)) return "movement-bounds";
        if (Time.unscaledTime >= s.nextCheck)
        {
            s.nextCheck = Time.unscaledTime + .35f;
            s.blocked = !Room(p, fit, r.BodyRatio);
        }
        return s.blocked ? "clearance" : null;
    }
    void ApplyBody(Rig r, FitState s)
    {
        var fit = s.native;
        if (s.mapped.Count == 0)
        {
            var bones = s.actor.PlayerBones;
            foreach (var part in bones.BodyPartColliders) s.mapped.Add(part);
            foreach (var part in bones.ArmorPlateColliders) s.mapped.Add(part);
            foreach (var part in s.mapped) centers[part] = fit;
        }
        bool changed = !Mathf.Approximately(fit.Ratio, r.BodyRatio);
        if (!fit.Apply(r.BodyRatio) || !MotorAligned(s.actor, fit.Ratio))
        {
            s.failed = true; ResetBody(s, r); BodyStatus(s, r, "controller-rejected"); return;
        }
        if (changed) InvalidateAim(s.actor);
        r.SetHostRatio(fit.Ratio); s.view = fit.Ratio;
        if (Time.unscaledTime >= s.nextResizeCheck) BodyStatus(s, r, "full");
    }
    internal float ViewRatio(Player p)
    {
        if (p) foreach (var pair in fitsByRig) if (pair.Value.actor == p) return pair.Value.view;
        return 1;
    }
    void RestoreLift()
    {
        viewLift.Restore(); liftedCamera = null;
    }
    void RenderLift(Camera camera)
    {
        if (rendering.Body != ViewMode || !PortraitInput.PlayerEye(camera)) return;
        Player p = null;
        foreach (var state in fitsByRig.Values)
            if (!state.ended && state.actor && state.actor.IsYourPlayer) { p = state.actor; break; }
        if (!p || !p.FirstPersonPointOfView || p.HandsController?.IsAiming == true ||
           p.ProceduralWeaponAnimation?.IsAiming == true || p.IsInventoryOpened || !Application.isFocused) return;
        float k = ViewRatio(p);
        if (Mathf.Approximately(k, 1)) return;
        var eye = camera.transform; var weapon = p.ProceduralWeaponAnimation?.HandsContainer?.WeaponRoot;
        float delta = BodySize.EyeShift(eye.position.y - p.Position.y, k);
        if (Mathf.Abs(delta) < .001f) return;
        if (Physics.SphereCast(eye.position, Mathf.Max(.04f, camera.nearClipPlane), Vector3.up * Mathf.Sign(delta),
             out var hit, Mathf.Abs(delta), occlusionMask, QueryTriggerInteraction.Ignore))
            delta = Mathf.Sign(delta) * Mathf.Max(0, hit.distance - .02f);
        RestoreLift();
        try
        {
            liftedCamera = camera;
            viewLift.Add(eye);
            if (weapon && weapon != p.Transform.Original && !p.PlayerBones.Head.Original.IsChildOf(weapon)) viewLift.Add(weapon);
            viewLift.Move(delta);
        }
        catch { RestoreLift(); throw; }
    }
}
