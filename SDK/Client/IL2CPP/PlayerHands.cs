using EFT;
using EFT.UI;
using EFT.InventoryLogic;
using UnityEngine;
using Gun = EFT.Player.FirearmController;

namespace CharacterBridge
{
    internal sealed partial class WorkshopRuntime
    {
        sealed partial class Equipment
        {
            // Read only the actor's own controller. Never resolve world pickups,
            // projectiles, loose magazines or interaction targets by scene searches.
            static bool Reaching(Player actor)
            {
                if (actor.LeftHandInteractionTarget && actor.ThirdIkWeight != null && actor.ThirdIkWeight.Value > 0) return true;
                if (actor._animators == null || actor._animators.Length == 0) return false;
                var body = actor.BodyAnimatorCommon;
                return body != null && (
                 body.HasParameter(PlayerAnimator.LOOT_PARAM_HASH) && body.GetBool(PlayerAnimator.LOOT_PARAM_HASH) ||
                 body.HasParameter(PlayerAnimator.INTERACT_PARAM_HASH) && body.GetBool(PlayerAnimator.INTERACT_PARAM_HASH));
            }
            static bool InHand(Player.BaseGrenadeHandsController controller)
            {
                var parts = controller.ThrowingParts;
                // ThrowGrenade disables the entire hand assembly when spawning a projectile.
                if (parts == null || parts.Length == 0) return controller._grenadeTransform && controller._grenadeTransform.gameObject.activeInHierarchy;
                for (int i = 0; i < parts.Length; i++) if (parts[i] && parts[i].gameObject.activeInHierarchy) return true;
                return false;
            }
            // An auxiliary item and the compass have separate lifetimes from
            // ControllerGameObject. Only accept a live visual owned by this actor.
            static Transform LeftVisual(Player actor)
            {
                if (!actor || actor.HealthController?.IsAlive != true) return null;
                if (actor.LeftHandController?.TryCast<EFT.ItemInHandSubsystem.LeftHandController>() is { } left)
                {
                    var prop = left._leftHandItem;
                    if (prop && prop.gameObject.activeInHierarchy && left._handBone && prop.parent == left._handBone &&
                       left._handBone == actor.PlayerBones?.LeftPalm) return prop;
                }
                if (actor.HandsController?.TryCast<Player.ItemHandsController>() is { } hands && hands && !hands.Destroyed &&
                   hands.CompassState?.Value == true && actor._propTransforms is { } props && props.Length > 0)
                {
                    var compass = props[0];
                    if (compass && compass.gameObject.activeInHierarchy && compass.parent &&
                       compass.parent == actor.PlayerBones?.Ribcage?.Original) return compass;
                }
                return null;
            }
            static Transform HandVisual(Player.AbstractHandsController controller)
            {
                if (!controller || controller.Destroyed) return null;
                var root = controller.ControllerGameObject;
                if (!root) return null;
                if (controller?.TryCast<Player.QuickUseItemController>() is { } quick)
                {
                    var child = quick._usableItemGameObject;
                    return child && child.transform.IsChildOf(root.transform) ? child.transform : null;
                }
                return root.transform;
            }
            static TreatmentSite Site(Player.MedsController meds)
            {
                // A multi-site treatment dequeues parts as each effect completes.
                var queue = meds.CurrentOperation?._bodyPartQueue;
                var current = queue != null ? (queue.Count > 0 ? queue.Peek() : EBodyPart.Common) :
                 meds._bodyParts.Length > 0 ? meds._bodyParts[0] : EBodyPart.Common;
                switch (current)
                {
                    case EBodyPart.Head: return TreatmentSite.Head;
                    case EBodyPart.Chest: return TreatmentSite.Chest;
                    case EBodyPart.Stomach: return TreatmentSite.Stomach;
                    case EBodyPart.LeftArm: return TreatmentSite.LeftArm;
                    case EBodyPart.RightArm: return TreatmentSite.RightArm;
                    case EBodyPart.LeftLeg: return TreatmentSite.LeftLeg;
                    case EBodyPart.RightLeg: return TreatmentSite.RightLeg;
                    default: return TreatmentSite.Common;
                }
            }
            static bool MagInHand(Gun gun)
            {
                var operation = gun.CurrentOperation;
                if (operation == null) return false;
                switch (operation)
                {
                    case var _ when operation.TryCast<Gun.ReloadExternalMagOperation>() is { } r:
                        return r._magAppeared ? !r._magInsertedToWeapon : r._magPulledOutFromWeapon && !r._magPuttedToRig;
                    case var _ when operation.TryCast<Gun.InsertMagOperation>() is { } insert: return insert._magAppeared && !insert._magInserted;
                    case var _ when operation.TryCast<Gun.PullOutMagOperation>() is { } remove: return remove._isMagPulledOut && !remove._isMagPutToRig;
                    default: return false;
                }
            }
            Gun.FirearmOperation previousOperation;
            HoldMotion operationMotion;
            HoldMotion ResolveMotion(Player actor, Player.AbstractHandsController controller, out TreatmentSite site)
            {
                site = TreatmentSite.Common;
                if (controller.Destroyed) return HoldMotion.Released;
                if (controller?.TryCast<Player.BaseGrenadeHandsController>() is { } grenade) return InHand(grenade) ? HoldMotion.Throwable : HoldMotion.Released;
                if (controller?.TryCast<Player.BaseKnifeController>() != null) return HoldMotion.Melee;
                if (controller?.TryCast<Player.QuickUseItemController>() != null) return HoldMotion.QuickUse;
                if (controller?.TryCast<Player.UsableItemController>() is { } device)
                {
                    if (device?.TryCast<PortableRangeFinderController>() != null && device.IsAiming) site = TreatmentSite.Head;
                    return HoldMotion.Device;
                }
                if (controller?.TryCast<Player.MedsController>() is { } meds)
                {
                    if (controller.Item?.TryCast<FoodDrink>() != null) return HoldMotion.Consume;
                    if (controller.Item?.TryCast<Meds>() != null) { site = Site(meds); return HoldMotion.Treat; }
                }
                if (controller?.TryCast<Gun>() is { } gun)
                {
                    if (gun.Item != null && gun.Item.IsStationaryWeapon) return HoldMotion.Released;
                    // The host's reload predicate does not cover all ammunition handling.
                    // Release the support hand without attaching a loose round or accessory.
                    var op = gun.CurrentOperation;
                    if (gun.IsInReloadOperation()) return HoldMotion.Reload;
                    if (!ReferenceEquals(previousOperation, op))
                    {
                        previousOperation = op;
                        operationMotion = Classify(op);
                    }
                    // The support wrist is free during a live weapon check.
                    // Only the trigger hand may drive the controller visual.
                    if (operationMotion is HoldMotion.Reload or HoldMotion.Inspect) return operationMotion;
                    if (Reaching(actor) || actor.LeftHandController?.InAction == true || gun.CompassState?.Value == true || gun.FirearmsAnimator?.Animator != null && gun.IsInInteraction())
                        return HoldMotion.Interact;
                    return HoldMotion.Firearm;
                }
                return HoldMotion.Shared;
            }
            static HoldMotion Classify(Gun.FirearmOperation op)
            {
                if (op?.TryCast<Gun.LauncherReload>() != null || op?.TryCast<Gun.LoadAmmoToUnderbarrelWeapon>() != null ||
                   op?.TryCast<Gun.DischargeAmmoFromUnderbarrelWeapon>() != null || op?.TryCast<Gun.DischargeOperation>() != null) return HoldMotion.Reload;
                if (op?.TryCast<Gun.UtilityOperation>() != null || op?.TryCast<Gun.LauncherUtilityOperation>() != null ||
                   op?.TryCast<Gun.ExamineMalfunctionTypeOperation>() != null || op?.TryCast<Gun.RepairMalfunction>() != null || op?.TryCast<Gun.RechamberOperation>() != null ||
                   op?.TryCast<Gun.RollCylinderOperation>() != null || op?.TryCast<Gun.ToggleLauncherOperation>() != null || op?.TryCast<Gun.ToggleBipodOperation>() != null ||
                   op?.TryCast<Gun.FoldStockOperation>() != null || op?.TryCast<Gun.AddModOperation>() != null || op?.TryCast<Gun.RemoveModOperation>() != null ||
                   op?.TryCast<Gun.DropBackpackOperation>() != null) return HoldMotion.Inspect;
                return HoldMotion.Firearm;
            }
            readonly Player actor;
            readonly RenderOffset auxiliary = new();
            readonly MagazineVisual magazine = new();
            Transform left;
            Player.AbstractHandsController controller;
            WalkState walk;
            bool ValidOwner => Body && (rig.Preview ? view && view.PlayerBody == Body : actor && actor.PlayerBody == Body);
            bool External => rig.Preview || actor && (!actor.IsYourPlayer || PlayerRoster.ExternalView(actor.PointOfView, owner.Views) || owner.stage?.Showing(actor) == true);
            Transform reportedItem;
            EPointOfView reportedView;
            HoldMotion reportedMotion;

            // Accept only wrist sockets owned by the current held visual.
            // A world reach, a loose magazine or a pooled item is not a grip.
            static bool Paired(Transform item, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Transform> targets,
                out Transform a, out Transform b)
            {
                a = b = null;
                if (targets == null || targets.Length < 2) return false;
                for (int i = 0; i < targets.Length; i++)
                {
                    var t = targets[i];
                    if (!t || t == item || !t.IsChildOf(item) || !t.gameObject.activeInHierarchy) continue;
                    if (!a) a = t;
                    else if (t != a && t != b)
                    {
                        if (b) return false;
                        b = t;
                    }
                }
                return a && b;
            }

            void PlayerPose(float dt)
            {
                if (owner.Dancing(rig))
                {
                    // Body clips own the arms. Do not carry a weapon anchor or
                    // a walking cycle across the transition back to locomotion.
                    left = held = heldParent = reportedItem = null;
                    walk = default;
                    rig.WalkWeight = 0;
                    rig.UpdatePose(0);
                    return;
                }
                left = LeftVisual(actor);
                var nextController = actor.HandsController;
                if (controller != nextController)
                {
                    // A pooled controller can change from firearm to melee,
                    // grenade or treatment without a body rebuild. Never let
                    // the previous firearm operation motion cross that handoff.
                    previousOperation = null;
                    operationMotion = HoldMotion.Firearm;
                    held = heldParent = null;
                    reportedItem = null;
                }
                controller = nextController;
                held = null;
                bool free = !controller || controller.TryCast<Player.EmptyHandsController>() != null;
                var context = actor.MovementContext;
                rig.WalkWeight = context != null && rig.P.ik > 0 ? walk.Advance(actor.Position, dt, actor.IsSprintEnabled, context.IsGrounded) : 0;
                float height = owner.handHeight.Value;
                if (!free)
                {
                    var item = HandVisual(controller);
                    if (item && item.gameObject.activeInHierarchy && item != rig.Anchor && !rig.Anchor.IsChildOf(item))
                    {
                        var motion = ResolveMotion(actor, controller, out var site);
                        var gun = controller.TryCast<Gun>();
                        bool resize = gun != null;
                        weaponType = resize ? PreviewGrip.WeaponType(gun.Item,
                            PlayerModelLoader.TWO_HANDED_FIREARM,
                            PlayerModelLoader.ONE_HANDED_FIREARM,
                            PlayerModelLoader.THROWABLE_WEAPON) : -1;
                        if (motion != HoldMotion.Released && motion != HoldMotion.World) held = item;
                        heldParent = held ? held.parent : null;
                        if (left && motion == HoldMotion.Firearm) motion = HoldMotion.Interact;
                        bool reaching = (motion is HoldMotion.Melee or HoldMotion.Throwable or HoldMotion.Device or HoldMotion.QuickUse) &&
                         (left || Reaching(actor));
                        int detail = !actor.IsYourPlayer && owner.Rendering.Cull && !rig.Skin.isVisible ? 2 : (int)rig.Detail;
                        float scale = resize && rig.ArmRatio < 1 ? owner.gunScale.Value : 0;
                        if (motion == HoldMotion.Firearm && actor.IsYourPlayer &&
                            actor.PointOfView == EPointOfView.ThirdPerson &&
                            (Paired(item, actor._ikTargets, out var a, out var b) ||
                             Paired(item, actor._gripReferences, out a, out b)))
                            rig.UpdateFirearm(item, a, b, height, scale, values.hands, dt, detail, owner.Rendering.Contacts);
                        else
                            rig.UpdateInteraction(item, motion, motion == HoldMotion.Shared && !resize ? 0 : height,
                                scale, values.hands, dt, detail, owner.Rendering.Contacts, site, reaching);
                        if (left && !rig.CaptureOffhand(left)) left = null;
                        return;
                    }
                }
                if (left)
                {
                    rig.UpdatePose(height, 0);
                    if (!rig.CaptureOffhand(left)) left = null;
                }
                else if (free && Reaching(actor))
                    rig.UpdateInteraction(null, HoldMotion.World, 0, 0, values.hands, dt, (int)rig.Detail, owner.Rendering.Contacts);
                else if (free)
                {
                    bool enabled = owner.autoFit.Value;
                    rig.UpdateRelaxedPose(height, enabled ? values.equipment["arms"] : 0,
                     enabled ? values.equipment["clearance"] * .001f + armRoom : 0);
                }
                else rig.UpdatePose(height, 0);
            }

            void DrawPlayer(Camera camera)
            {
                if (left && left == LeftVisual(actor) && !camera.transform.IsChildOf(left) && rig.TryOffhandOffset(left, out var shift))
                    auxiliary.Apply(camera, left, shift);
                if (!held || !controller || actor.HandsController != controller || controller.Destroyed) return;
                var grenade = controller.TryCast<Player.BaseGrenadeHandsController>();
                if (grenade && !InHand(grenade)) return;
                if (!HeldGrip.Apply(offset, camera, rig, held, heldParent, HandVisual(controller))) return;
                if (actor.IsYourPlayer && (reportedItem != held || reportedView != actor.PointOfView || reportedMotion != rig.CurrentHold))
                {
                    reportedItem = held;
                    reportedView = actor.PointOfView;
                    reportedMotion = rig.CurrentHold;
                    owner.log($"Player grip {rig.P.id} view={reportedView} motion={reportedMotion} camera={camera.name} scale={Mathf.Lerp(1, rig.ItemScale, rig.P.ik):F3} sockets={rig.HasWeaponTargets} supportMm={rig.LeftContact.after*1000:F2} reachMm={rig.MaxUnreachable*1000:F2}");
                }
                if (rig.CurrentHold == HoldMotion.Reload && controller.TryCast<Gun>() is { } gun && MagInHand(gun))
                    magazine.Apply(camera, held, rig);
            }
        }
    }
}
