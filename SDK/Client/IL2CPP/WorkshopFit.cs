using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using UnityEngine;
using Region = CharacterBridge.WearableFit.Region;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    internal sealed partial class Tuning : IDisposable
    {
        readonly List<Action> release = new();
        readonly Action<Tuning> schedule;
        internal Tuning(ConfigFile cfg, string id, string label, Action<Tuning> schedule)
        {
            this.schedule = schedule;
            bool save = cfg.SaveOnConfigSet;
            cfg.SaveOnConfigSet = false;
            try { BindEquipment(cfg, id, label); BindHands(cfg, id, label); }
            catch { Dispose(); throw; }
            finally { cfg.SaveOnConfigSet = save; }
        }
        internal bool Save(bool force)
        {
            if (pendingFit) SaveFit(force);
            if (pendingHands) SaveHands(force);
            return !pendingFit && !pendingHands;
        }
        public void Dispose()
        {
            foreach (var stop in release) stop();
            release.Clear();
        }
    }

    readonly Dictionary<string, Tuning> tuning = new(StringComparer.OrdinalIgnoreCase);
    readonly List<Tuning> pendingWrites = new();
    void Schedule(Tuning item)
    {
        if (!pendingWrites.Contains(item)) pendingWrites.Add(item);
    }
    void FlushTuning(bool force)
    {
        for (int i = pendingWrites.Count - 1; i >= 0; i--)
            if (pendingWrites[i].Save(force)) pendingWrites.RemoveAt(i);
    }
    readonly HashSet<Equipment> fitted = new();
    internal void IncludeProxies(PlayerBody body, HashSet<Renderer> targets)
    {
        foreach (var item in fitted) if (item.Body == body) item.IncludeProxies(targets);
    }
    internal PortraitConfiguration Rendering;
    ConfigEntry<bool> autoFit, stack, looseWearables;
    ConfigEntry<float> width, height, depth, surface, handHeight, gunScale;
    void SetupFit()
    {
        const string section = "装备适配";
        looseWearables = Config.Bind(section, "识别独立腰腿挂件", true, "匹配角色骨盆和腿部的小型独立挂件。");
        autoFit = Config.Bind(section, "自动适配穿戴装备", true, "按展示骨架调整角色穿戴物。关闭后恢复原骨骼。");
        stack = Config.Bind(section, "胸挂叠穿留量", false, "有可见的护甲时，为外层胸挂留出空间。");
        ConfigEntry<float> Slider(string group, string key, string help, float min, float max) =>
            Config.Bind(group, key, 1f, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
        ConfigEntry<float> Axis(string key) => Slider(section, key, "穿戴物自动适配结果的倍率。", .75f, 1.35f);
        width = Axis("左右宽度");
        height = Axis("上下高度");
        depth = Axis("前后厚度");
        surface = Slider(section, "躯干轮廓修正", "按角色静止网格调整装备轮廓。", 0, 1);
        handHeight = Slider("动作", "手部高度适配", "按肩线、臂长和可达范围调整双手与手持物。", 0, 1.5f);
        gunScale = Slider("动作", "第三人称枪模缩放", "按臂展缩放第三人称和预览的手持枪械。", 0, ArmSize.MaxStrength);
    }

    void RegisterTuning(string id, string label)
    {
        if (!tuning.ContainsKey(id)) tuning.Add(id, new Tuning(Config, id, label, Schedule));
    }

    internal HandValues Hands(string id) => tuning.TryGetValue(id, out var values) ? values.hands : null;

    internal PreviewStage.IEquipment Fit(Rig rig, Portrait effect, Material[] templates, Player actor = null)
    {
        var view = rig.Preview ? Previews.FindView(rig.Drivers[0]) : null;
        if (rig.Preview ? !view || !view.PlayerBody : !actor || !actor.PlayerBody) return null;
        if (!tuning.TryGetValue(rig.P.id, out var values)) return null;
        var result = new Equipment(this, rig, view, values, actor);
        result.effect = effect;
        rig.GearPortrait = effect;
        try { result.look = GearPass.Look.From(templates); }
        catch (Exception e) { log("Workshop gear using default palette: " + e.Message); }
        fitted.Add(result);
        return result;
    }

    static void BeforeUndress(PlayerBody.SlotView __instance)
    {
        if (observer == null || __instance == null || observer.fitted.Count == 0 && observer.hidden.Count == 0) return;
        try
        {
            observer.gear.Restore();
            observer.gearAt = 0;
            observer.hidden.Clear();
            var body = __instance._playerBody;
            foreach (var item in observer.fitted)
                if (item.Body == body) item.Reset();
        }
        catch (Exception e) { observer.log("Workshop undress: " + e.Message); }
    }

    sealed partial class Equipment : PreviewStage.IEquipment
    {
        readonly WorkshopRuntime owner;
        readonly Rig rig;
        readonly PlayerModelView view;
        readonly Tuning values;
        internal readonly PlayerBody Body;
        readonly Dictionary<Renderer, WearableBinding> bindings = new();
        readonly Dictionary<Renderer, (Transform bone, Region zone)> requested = new();
        readonly List<Renderer> stale = new();
        readonly RenderOffset offset = new();
        WearableFit fit;
        WearShape shape;
        WearableBinding cover;
        float armRoom;
        int lastCount = -1;
        Transform held, heldParent;
        int mask;
        int SelectedMask => rig.Preview || actor && actor.IsYourPlayer ? owner.mask : 0;
        bool failed, layered;
        long retryAt;
        int failureCount;
        float reportedScale = -1;
        bool gripFailed;
        long next;
        long poseSyncWarningAt;

        internal Equipment(WorkshopRuntime owner, Rig rig, PlayerModelView view, Tuning values, Player actor)
        {
            this.owner = owner;
            this.rig = rig;
            this.view = view;
            this.values = values;
            this.actor = actor;
            Body = actor ? actor.PlayerBody : view.PlayerBody;
        }

        readonly PreviewAnimator previewAnimator = new();
        Animator sampledAnimator;
        bool reportedOperation;

        void FollowAnimator(bool valid)
        {
            var poser = valid ? view.ModelPlayerPoser : null;
            var animator = poser ? poser.PlayerAnimatorController : null;
            if (animator ? sampledAnimator == animator : ReferenceEquals(sampledAnimator, null)) return;
            sampledAnimator = animator;
            animatorUnavailable = operationUnavailable = false;
            reportedOperation = false;
            try { previewAnimator.Bind(animator); }
            catch (Exception error)
            {
                // Parameter sampling does not require a culling override.
                owner.log("Preview animation culling unavailable: " + error.Message);
            }
        }

        public void Pose(float dt)
        {
            bool valid = ValidOwner;
            if (rig.Preview) FollowAnimator(valid && rig.Showing);
            if (!valid || !External || !rig.Showing)
            {
                walk = default;
                rig.WalkWeight = 0;
                if (fit != null) Reset();
                held = heldParent = left = null;
                controller = null;
                previousOperation = null;
                operationMotion = HoldMotion.Firearm;
                reportedItem = null;
                reportedOperation = false;
                if (rig.Showing) rig.UpdatePose();
                return;
            }
            // A pooled slot can be incomplete for a few frames while the
            // native body is rebuilding. Keep rendering fail-closed until a
            // bounded retry instead of permanently disabling adaptation.
            if (failed)
            {
                if (Environment.TickCount64 < retryAt) return;
                failed = false;
                Reset();
            }
            try
            {
                if (!rig.Preview) PlayerPose(dt);
                else if ((held = FindHeld()) != null)
                {
                    heldParent = held.parent;
                    int type = WeaponType(out bool operation);
                    weaponType = type;
                    var mode = PreviewGrip.NativeMotion(type, PlayerModelLoader.TWO_HANDED_FIREARM,
                        PlayerModelLoader.ONE_HANDED_FIREARM, PlayerModelLoader.MELEE_WEAPON,
                        PlayerModelLoader.THROWABLE_WEAPON, operation);
                    bool inspecting = mode == HoldMotion.Inspect;
                    if (inspecting != reportedOperation)
                    {
                        reportedOperation = inspecting;
                        owner.log($"Preview weapon {rig.P.id} operation={(inspecting ? "start" : "end")} source=animator");
                    }
                    float strength = PreviewGrip.Strength(type, PlayerModelLoader.TWO_HANDED_FIREARM,
                        PlayerModelLoader.ONE_HANDED_FIREARM, rig.ArmRatio, owner.gunScale.Value);
                    rig.UpdateInteraction(held, mode, owner.handHeight.Value, strength, values.hands,
                        dt, 0, owner.Rendering.Contacts);
                }
                else
                {
                    reportedOperation = false;
                    bool enabled = owner.autoFit.Value;
                    rig.UpdateRelaxedPose(owner.handHeight.Value, enabled ? values.equipment["arms"] : 0,
                        enabled ? values.equipment["clearance"] * .001f + armRoom : 0);
                }
                gripFailed = false;
            }
            catch (Exception e)
            {
                if (!gripFailed) owner.log("Workshop grip fallback " + rig.P.id + ": " + e);
                gripFailed = true;
                held = null;
                rig.UpdatePose();
            }
            // Losing an optional clothing slot must not disable weapon scaling.
            if (failed || observer != owner) return;
            try
            {
                var adjustment = new Vector3(owner.width.Value, owner.height.Value, owner.depth.Value);
                if (fit != null && (fit.Detail != (int)rig.Detail || fit.Adjustment != adjustment || fit.Revision != values.equipment.Revision ||
                    strengthAtBind != owner.surface.Value) && !owner.Dragging) Reset();
                if (fit == null)
                {
                    fit = new WearableFit(rig, adjustment, owner.surface.Value, values.equipment, (int)rig.Detail);
                    strengthAtBind = owner.surface.Value;
                }
                if (Environment.TickCount64 >= next || SelectedMask != mask || owner.stack.Value != layered ||
                    previousHand != held || loose != owner.looseWearables.Value || dressing != owner.autoFit.Value)
                {
                    long start = rig.Preview ? 0 : Diagnostics.FrameTrace.Start();
                    Refresh();
                    if (start != 0 && Diagnostics.FrameTrace.Current is { } trace)
                    {
                        trace.Work.Refresh += Diagnostics.FrameTrace.Since(start);
                        trace.Work.Refreshes++;
                    }
                }
                foreach (var binding in bindings.Values) binding.Update();
                ApplySurface();
            }
            catch (Exception e)
            {
                failed = true;
                retryAt = Environment.TickCount64 + Math.Min(4000L, 250L << Math.Min(failureCount++, 4));
                Reset();
                owner.log("Workshop equipment fallback " + rig.P.id + ": " + e);
            }
        }
        float strengthAtBind;

        // Only visible chest garments affect contact, compression and cloth.
        // Reuse the baked mesh and let WearShape throttle fallback baking.
        void ApplySurface()
        {
            bool armor = false, vest = false;
            WearableBinding coverage = null;
            foreach (var binding in bindings.Values)
            {
                if (!WearableFit.Garment(binding.Zone) || !binding.HasSurface) continue;
                if (binding.Zone == Region.Armor) armor = true;
                else vest = true;
                if (binding.Coverage != null && (coverage == null || binding.Zone == Region.Armor))
                    coverage = binding;
            }
            float weight = armor ? (vest ? 1 : .9f) : vest ? .65f : 0;
            if (weight == 0 || cover != coverage)
            {
                shape?.Dispose();
                shape = null;
                cover = coverage;
            }
            rig.GearDamping = Mathf.Clamp01(weight * values.equipment["damping"]);
            if (weight == 0)
            {
                armRoom = 0;
                rig.GearJob = null;
                return;
            }
            var profile = fit.Profile;
            armRoom = weight * Mathf.Clamp(.031f + profile.Sample(profile.width, .7f) - profile.halfSpan, .024f, .068f);
            if (shape == null && WearShape.Prepare(rig, fit))
                shape = new WearShape(rig, fit, coverage?.Coverage);
            shape?.Set(weight * values.equipment["compress"]);
        }

        void Collect(Renderer renderer, Transform bone, Region zone)
        {
            if (!renderer || renderer.isPartOfStaticBatch || renderer == rig.Skin ||
                fit.Owns(renderer.transform) || Excluded(renderer.transform) || Array.IndexOf(rig.Drivers, renderer) >= 0 ||
                GearVisibility.Held(renderer.transform, held)) return;
            // Native arrays often expose only the Renderer wrapper.
            Renderer typed = MeshRendererOf(renderer);
            if (!typed || typed is SkinnedMeshRenderer skin && skin.sharedMesh &&
                skin.sharedMesh.name == rig.P.firstPerson) return;
            requested.TryAdd(typed, (bone, zone));
        }

        void CollectRoot(Transform root, Transform bone, Region zone)
        {
            if (!root || rig.Anchor.IsChildOf(root) || root == rig.Anchor || fit.Owns(root)) return;
            foreach (var item in root.GetComponentsInChildren<Renderer>(true)) Collect(item, bone, zone);
        }

        void Skip(Renderer renderer)
        {
            if (!renderer || renderer == rig.Skin || renderer.isPartOfStaticBatch ||
                Array.IndexOf(rig.Drivers, renderer) >= 0 || fit.Owns(renderer.transform) ||
                GearVisibility.Held(renderer.transform, held)) return;
            var typed = MeshRendererOf(renderer);
            if (!typed || typed is SkinnedMeshRenderer skin && skin.sharedMesh &&
                skin.sharedMesh.name == rig.P.firstPerson) return;
            excluded.Add(typed.transform);
            ignored.Add(typed);
        }

        void SkipRoot(Transform root)
        {
            if (!root || root == rig.Anchor || rig.Anchor.IsChildOf(root) ||
                fit.AnchorFor(root) == root || GearVisibility.Held(root, held)) return;
            excluded.Add(root);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) Skip(renderer);
        }

        void Refresh()
        {
            next = Environment.TickCount64 + (850L << (int)rig.Detail);
            mask = SelectedMask;
            layered = owner.stack.Value;
            requested.Clear();
            SnapshotWeapons();
            var slots = Body.SlotViews;
            int count = slots?.Count ?? 0;
            bool armor = false;
            if (layered && (mask & 16) == 0)
                for (int i = 0; i < count; i++)
                {
                    var slot = slots.GetByIndex(i);
                    if (slot?.EquipmentSlot != EquipmentSlot.ArmorVest || slot.Renderers == null) continue;
                    foreach (var r in slot.Renderers)
                        if (r && r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff) { armor = true; break; }
                }
            for (int i = 0; i < count; ++i)
            {
                var slot = slots.GetByIndex(i);
                if (slot == null) continue;
                int bit = SlotBit(slot.EquipmentSlot);
                if ((bit & OutfitPolicy.Worn) == 0 || (mask & bit) != 0)
                {
                    if (slot.Model)
                    {
                        var mount = slot.EquipmentSlot switch
                        {
                            EquipmentSlot.FirstPrimaryWeapon => PreviewWeapons.Mount.Sling,
                            EquipmentSlot.SecondPrimaryWeapon => PreviewWeapons.Mount.Back,
                            EquipmentSlot.Holster => PreviewWeapons.Mount.Holster,
                            _ => PreviewWeapons.Mount.None
                        };
                        if (mount != PreviewWeapons.Mount.None && (mask & bit) == 0)
                            Carry(slot.Model.transform, slot._bone, mount, Identify(slot._item ?? slot._slot?.ContainedItem));
                        else excluded.Add(slot.Model.transform);
                    }
                    if ((mask & bit) != 0)
                    {
                        if (slot.Renderers is { } off) foreach (var item in off) Skip(item);
                        if (slot.Model) SkipRoot(slot.Model.transform);
                        if (slot.Dresses is { } clothing) foreach (var dress in clothing) if (dress) SkipRoot(dress.transform);
                    }
                    continue;
                }
                var zone = slot.EquipmentSlot switch
                {
                    EquipmentSlot.Eyewear => Region.Eyes, EquipmentSlot.Headwear => Region.Helmet,
                    EquipmentSlot.Earpiece => Region.Headset, EquipmentSlot.FaceCover => Region.Mask,
                    EquipmentSlot.ArmorVest => Region.Armor,
                    EquipmentSlot.TacticalVest => armor ? Region.OuterTorso : Region.Vest,
                    _ => Region.Auto
                };
                if (!dressing || !fit.Ready) continue;
                var bone = slot._bone;
                if (slot.Renderers is { } items) foreach (var item in items) Collect(item, bone, zone);
                if (slot.Model) CollectRoot(slot.Model.transform, bone, zone);
                if (slot.Dresses is { } dresses) foreach (var dress in dresses) if (dress) CollectRoot(dress.transform, bone, zone);
            }
            InspectAttachments();
            foreach (var item in ignored) requested.Remove(item);
            foreach (var (renderer, binding) in bindings)
                if (!requested.TryGetValue(renderer, out var target) || !binding.Matches(renderer, target.bone, target.zone))
                {
                    binding.Dispose();
                    stale.Add(renderer);
                }
            foreach (var old in stale) bindings.Remove(old);
            stale.Clear();
            foreach (var (renderer, target) in requested)
            {
                if (bindings.TryGetValue(renderer, out var existing)) { existing.RefreshMaterials(); continue; }
                var binding = new WearableBinding(fit, renderer, target.bone, target.zone);
                if (binding.Bound) bindings.Add(renderer, binding);
                else binding.Dispose();
            }
            if (lastCount != bindings.Count)
            {
                lastCount = bindings.Count;
                owner.log($"Workshop fitting {rig.P.id} slots={count} bound={lastCount} held={(bool)held}");
            }
        }

        internal void IncludeProxies(HashSet<Renderer> targets)
        {
            foreach (var binding in bindings.Values)
                if (binding.Zone == Region.Eyes && binding.Display && binding.Display.enabled)
                    targets.Add(binding.Display);
        }

        HeldVisuals danceItem;

        public void Before(Camera camera)
        {
            if (!ValidOwner || !External) return;
            if (rig.Skin.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return;
            bool dancing = owner.Dancing(rig);
            if (!dancing && rig.Preview && held && !gripFailed)
            {
                // MenuPlayerPoser can finish its drag/rotation after the
                // session tick.  Re-sample the native hand pose immediately
                // before the camera pass so the custom dual skeleton and the
                // held weapon use the same frame, instead of one frame behind.
                try { SyncPreviewHold(); }
                catch (Exception error)
                {
                    // A transient pooled-view race should keep the previous
                    // valid grip for this frame, not permanently disable all
                    // later weapon adaptation.
                    if (Environment.TickCount64 >= poseSyncWarningAt)
                    {
                        poseSyncWarningAt = Environment.TickCount64 + 2000;
                        owner.log("Workshop preview pose sync fallback: " + error.Message);
                    }
                }
            }
            if (dancing && rig.Preview && held)
                (danceItem ??= new HeldVisuals()).Refresh(held.gameObject);
            else danceItem?.Restore();
            // A dance may begin after PlayerPose. Do not offset a stowed
            // controller while the body clip owns the wrists.
            if (!dancing && !rig.Preview && !gripFailed)
            {
                try { DrawPlayer(camera); }
                catch (Exception e)
                {
                    Restore();
                    owner.log("Player item draw fallback: " + e.Message);
                    gripFailed = true;
                }
            }
            else if (!dancing && rig.Preview && held && !gripFailed)
            {
                try
                {
                    var original = held.localScale;
                    if (HeldGrip.Apply(offset, camera, rig, held, heldParent, FindHeld()) && !owner.Dragging &&
                        reportedScale != owner.gunScale.Value)
                    {
                        reportedScale = owner.gunScale.Value;
                        float applied = held.localScale.magnitude / Mathf.Max(original.magnitude, .0001f);
                        owner.log($"Workshop grip {rig.P.id} type={weaponType} arm={rig.ArmRatio:F3} slider={reportedScale:F2} applied={applied:F3}");
                    }
                }
                catch (Exception e)
                {
                    offset.Restore();
                    if (!gripFailed) owner.log("Workshop grip draw fallback: " + e.Message);
                    gripFailed = true;
                }
            }
            else reportedScale = -1;
            if (failed || observer != owner) return;
            ShowCarried(camera, dancing && owner.stage?.HideCarried == true);
            foreach (var binding in bindings.Values) if (!binding.Skinned) binding.Apply(camera);
            Shade(camera);
        }

        void SyncPreviewHold()
        {
            var current = FindHeld();
            if (!current || !current.gameObject.activeInHierarchy) return;
            if (held != current)
            {
                held = current;
                heldParent = current.parent;
            }
            int type = WeaponType(out bool operation);
            weaponType = type;
            var mode = PreviewGrip.NativeMotion(type, PlayerModelLoader.TWO_HANDED_FIREARM,
                PlayerModelLoader.ONE_HANDED_FIREARM, PlayerModelLoader.MELEE_WEAPON,
                PlayerModelLoader.THROWABLE_WEAPON, operation);
            float strength = PreviewGrip.Strength(type, PlayerModelLoader.TWO_HANDED_FIREARM,
                PlayerModelLoader.ONE_HANDED_FIREARM, rig.ArmRatio, owner.gunScale.Value);
            rig.UpdateInteraction(held, mode, owner.handHeight.Value, strength, values.hands,
                0, 0, owner.Rendering.Contacts);
        }

        public void After(Camera camera)
        {
            magazine.After(camera);
            auxiliary.After(camera);
            offset.After(camera);
            extras.Restore(camera);
            foreach (var entry in carried) entry.visual.Restore(camera);
            foreach (var binding in bindings.Values) binding.After(camera);
        }

        public void Restore()
        {
            danceItem?.Restore();
            magazine.Restore();
            auxiliary.Restore();
            offset.Restore();
            extras.Restore();
            foreach (var entry in carried) entry.visual.Restore();
            foreach (var binding in bindings.Values) binding.Restore();
        }

        internal void Reset()
        {
            Restore();
            DropCarried();
            armRoom = rig.GearDamping = 0;
            rig.GearJob = null;
            shape?.Dispose();
            shape = null;
            cover = null;
            gatherAt = 0;
            items.Clear();
            seen.Clear();
            next = 0;
            offset.Restore();
            foreach (var binding in bindings.Values) binding.Dispose();
            bindings.Clear();
            requested.Clear();
            fit?.Dispose();
            fit = null;
        }
        public void Dispose()
        {
            owner.fitted.Remove(this);
            try { previewAnimator.Dispose(); }
            catch (Exception e) { owner.log("Preview animator restore: " + e.Message); }
            try { Reset(); }
            finally { rig.GearPortrait = null; }
        }
    }
}
