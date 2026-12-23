using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using UnityEngine;
using Key = CharacterBridge.PreviewWeapons.Key;
using Mount = CharacterBridge.PreviewWeapons.Mount;
using Region = CharacterBridge.WearableFit.Region;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    sealed partial class Equipment
    {
        readonly List<(CarriedVisual visual, Mount mount, Key key)> carried = new();
        readonly HashSet<Transform> excluded = new();
        readonly HashSet<Renderer> ignored = new();
        readonly GearVisibility extras = new();
        PreviewWeapons.Loadout loadout;
        Transform previousHand;
        Key handKey;
        bool loose, dressing;
        long findAt;
        int weaponType;

        static Key Identify(Item item)
        {
            if (item == null) return default;
            var source = item.CurrentAddress?.Container?.ID switch
            {
                nameof(EquipmentSlot.FirstPrimaryWeapon) => Mount.Sling,
                nameof(EquipmentSlot.SecondPrimaryWeapon) => Mount.Back,
                nameof(EquipmentSlot.Holster) => Mount.Holster,
                _ => Mount.None
            };
            return new Key(item.Id, item.TemplateId.ToString(), source,
                item.TryCast<Weapon>() != null && item.TryCast<Pistol>() == null);
        }

        bool animatorUnavailable, operationUnavailable;
        int WeaponType(out bool operation)
        {
            operation = false;
            int type = -1;
            if (!animatorUnavailable)
            {
                try
                {
                    PreviewAnimator.Read(sampledAnimator, PlayerAnimator.WEAPON_TYPE,
                        PlayerAnimator.UI_WEAPON_OPERATION, out type, out operation, !operationUnavailable);
                }
                catch (Exception error)
                {
                    if (type >= 0) operationUnavailable = true;
                    else animatorUnavailable = true;
                    owner.log("Preview animator parameters unavailable: " + error.Message);
                }
            }
            if (type >= 0) return type;
            // _weaponAnimationType indexes random actions, not weapon classes.
            // Only trust the body item when the loader still owns this visual.
            var prefab = view._playerModelLoader?._weaponPrefab;
            if (!prefab || prefab.transform != held) return -1;
            var item = Body._itemInHands?.Value;
            if (item?.TryCast<Pistol>() != null) return PlayerModelLoader.ONE_HANDED_FIREARM;
            if (item?.TryCast<Weapon>() != null) return PlayerModelLoader.TWO_HANDED_FIREARM;
            if (item?.TryCast<ThrowWeap>() != null) return PlayerModelLoader.THROWABLE_WEAPON;
            return -1;
        }

        Transform FindHeld()
        {
            var poser = view.ModelPlayerPoser;
            var chest = poser ? poser.PBones?.Ribcage?.Original : null;
            if (!chest || !chest.IsChildOf(rig.Anchor))
                chest = rig.Anchor.Find("Base HumanSpine1/Base HumanSpine2/Base HumanSpine3/Base HumanRibcage");
            // The loader can retain the old prefab on a holster. Prefer the
            // current chest attachment just as in the 4.1 preview path.
            var weapon = view._playerModelLoader?._weaponPrefab;
            if (weapon && weapon.gameObject.activeInHierarchy && weapon.transform.IsChildOf(rig.Anchor) &&
                (!chest || weapon.transform.parent == chest)) return weapon.transform;
            if (!chest) return null;
            if (held && held.parent == chest && held.gameObject.activeInHierarchy) return held;
            if (!held && Environment.TickCount64 < findAt) return null;
            findAt = Environment.TickCount64 + 250;
            for (int i = 0; i < chest.childCount; i++)
            {
                var child = chest.GetChild(i);
                if (child.gameObject.activeInHierarchy && child.GetComponent<WeaponPrefab>()) return child;
            }
            if (weapon && weapon.gameObject.activeInHierarchy && weapon.transform.IsChildOf(chest))
                return weapon.transform;
            return null;
        }

        void DropCarried()
        {
            extras.Restore();
            foreach (var entry in carried) entry.visual.Dispose();
            carried.Clear();
            excluded.Clear();
            ignored.Clear();
            previousHand = null;
            loadout = default;
            handKey = default;
        }

        void SnapshotWeapons()
        {
            DropCarried();
            loose = owner.looseWearables.Value;
            dressing = owner.autoFit.Value;
            previousHand = held;
            var inventory = Body.Equipment;
            var sling = inventory?.GetSlot(EquipmentSlot.FirstPrimaryWeapon);
            var back = inventory?.GetSlot(EquipmentSlot.SecondPrimaryWeapon);
            var pistol = inventory?.GetSlot(EquipmentSlot.Holster);
            loadout = new PreviewWeapons.Loadout
            {
                sling = Identify(sling?.ContainedItem), back = Identify(back?.ContainedItem),
                holster = Identify(pistol?.ContainedItem), complete = sling != null && back != null
            };
            handKey = Identify(Body._itemInHands?.Value);
        }

        void Carry(Transform item, Transform hint, Mount mount, Key key)
        {
            if (!item || item == rig.Anchor || rig.Anchor.IsChildOf(item) || !item.IsChildOf(rig.Anchor) ||
                fit.Owns(item) || fit.AnchorFor(item) == item || GearVisibility.Held(item, held) ||
                !excluded.Add(item)) return;
            var driver = fit.AnchorFor(item.parent) ?? fit.AnchorFor(hint);
            var socket = dressing && fit.Ready && (mount == Mount.Sling || mount == Mount.Back)
                ? fit.Socket(driver, Region.Torso) : null;
            carried.Add((new CarriedVisual(item, driver, socket), mount, key));
        }

        void Inspect(Transform bone, Mount mount)
        {
            if (!bone || !bone.IsChildOf(rig.Anchor)) return;
            for (int i = 0; i < bone.childCount; ++i)
            {
                var item = bone.GetChild(i);
                if (excluded.Contains(item) || !item.gameObject.activeInHierarchy || !item.GetComponent<WeaponPrefab>()) continue;
                Carry(item, bone, mount, default);
            }
        }

        bool Excluded(Transform item)
        {
            for (var parent = item; parent && parent != rig.Anchor; parent = parent.parent)
                if (excluded.Contains(parent)) return true;
            return false;
        }

        void InspectAttachments()
        {
            var bones = Body.PlayerBones;
            if (bones)
            {
                Inspect(bones.HolsterPrimary, Mount.Sling);
                Inspect(bones.HolsterPrimaryAlternative, Mount.Sling);
                Inspect(bones.HolsterSecondary, Mount.Back);
                Inspect(bones.HolsterSecondaryAlternative, Mount.Back);
            }
            if (held && loadout.complete && loadout.Primaries == 1 && held.GetComponent<WeaponPrefab>() is { } source)
                foreach (var candidate in rig.Anchor.GetComponentsInChildren<WeaponPrefab>(false))
                {
                    if (!candidate || Excluded(candidate.transform) ||
                        !PreviewWeapons.ExtraRoot(rig.Anchor, held, candidate.transform, source._weaponObject, candidate._weaponObject) ||
                        candidate.GetComponentInParent<PlayerBody>() != Body) continue;
                    Carry(candidate.transform, null, Mount.Extra, default);
                }
            if (!fit.Ready || !dressing && !OutfitPolicy.AllWorn(mask)) return;
            foreach (var dress in rig.Anchor.GetComponentsInChildren<EFT.Visual.Dress>(true))
                if (dress && !Excluded(dress.transform)) CollectRoot(dress.transform, null, Region.Auto);
            if (loose)
                foreach (var sourceMesh in rig.Anchor.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!sourceMesh || requested.ContainsKey(sourceMesh) || Excluded(sourceMesh.transform)) continue;
                    var anchor = fit.LooseAnchor(sourceMesh);
                    if (anchor) Collect(sourceMesh, anchor, Region.Auto);
                }
            if (OutfitPolicy.AllWorn(mask))
            {
                foreach (var renderer in requested.Keys) ignored.Add(renderer);
                requested.Clear();
            }
        }

        void ShowCarried(Camera camera, bool hideForAction)
        {
            if (ignored.Count > 0) extras.Hide(camera, ignored, held);
            if (carried.Count == 0) return;
            bool active = held && previousHand == held && held.gameObject.activeInHierarchy;
            var selected = active ? loadout.Resolve(handKey,
                weaponType == PlayerModelLoader.TWO_HANDED_FIREARM, out _) : Mount.None;
            float scale = ArmSize.DisplayFactor(rig.ArmRatio, owner.gunScale.Value, rig.P.ik);
            foreach (var (visual, mount, key) in carried)
            {
                bool hide = hideForAction || active && loadout.Hide(mount, key, handKey, selected, false);
                if (mount == Mount.Extra && !hide) continue;
                bool side = mount == Mount.Holster;
                visual.Apply(camera, hide, !side, side ? 1 : scale, held);
            }
        }
    }
}
