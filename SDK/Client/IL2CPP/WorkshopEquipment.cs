using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EFT.InventoryLogic;
using UnityEngine;

namespace CharacterBridge;

// Collect only the local PMC's slot renderers. Keep the previous camera's
// ownership separate from the cached candidate list, including pooled bodies.
internal sealed partial class WorkshopRuntime
{
    readonly GearVisibility gear = new();
    readonly HashSet<Renderer> hidden = new();
    long gearAt;
    int mask;
    bool gearFailed;

    void SetupGear()
    {
        SetupFit();
        SetupShading();
        closet.names = new[] { "头盔", "耳机", "面罩", "眼镜", "护甲", "胸挂", "背包", "臂带",
            "口袋与狗牌", "背负主武器", "背负副武器", "手枪与刀鞘" };
        closet.all = Config.Bind("装备显示", "一键隐藏装备", false, "隐藏本机角色和预览的穿戴与收纳装备，保留手中武器。");
        closet.worn = Config.Bind("装备适配", "装备幻化", false, "隐藏穿戴装备，保留收纳武器。优先使用一键隐藏。");
        closet.slots = new ConfigEntry<bool>[closet.names.Length];
        for (int i = 0; i < closet.slots.Length; ++i)
            closet.slots[i] = Config.Bind("装备显示", "隐藏" + closet.names[i], false, "只影响本机显示。");
    }

    internal static int SlotBit(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.Headwear => 1,
        EquipmentSlot.Earpiece => 2,
        EquipmentSlot.FaceCover => 4,
        EquipmentSlot.Eyewear => 8,
        EquipmentSlot.ArmorVest => 16,
        EquipmentSlot.TacticalVest => 32,
        EquipmentSlot.Backpack => 64,
        EquipmentSlot.ArmBand => 128,
        EquipmentSlot.Pockets or EquipmentSlot.Dogtag => 256,
        EquipmentSlot.FirstPrimaryWeapon => 512,
        EquipmentSlot.SecondPrimaryWeapon => 1024,
        EquipmentSlot.Holster or EquipmentSlot.Scabbard => 2048,
        _ => 0
    };

    void UpdateGear()
    {
        RecoverShading();
        gear.Restore();
        if (gearFailed) return;
        int next = 0;
        for (int i = 0; i < closet.slots.Length; ++i)
            if (OutfitPolicy.Hidden(closet.all.Value, closet.worn.Value, i, closet.slots[i].Value)) next |= 1 << i;
        if (next == mask && (next == 0 || Environment.TickCount64 < gearAt)) return;
        mask = next;
        gearAt = Environment.TickCount64 + 250;
        hidden.Clear();
        if (mask == 0) return;
        try
        {
            foreach (var (view, request) in views)
            {
                if (!view || !view.isActiveAndEnabled || !view.LoadingComplete ||
                    !Same(request.Visual.Customization, Current?.Customization)) continue;
                var body = view.PlayerBody;
                if (!body || body.SlotViews is not { } slots) continue;
                var held = body._itemInHands?.Value;
                var weapon = view._playerModelLoader?._weaponPrefab;
                var hand = weapon ? weapon.transform : null;
                int count = slots.Count;
                for (int i = 0; i < count; ++i)
                {
                    var slot = slots.GetByIndex(i);
                    if (slot == null || (SlotBit(slot.EquipmentSlot) & mask) == 0 || Same(held, slot._item)) continue;
                    if (slot.Renderers is { } renderers)
                        foreach (var r in renderers) if (r && !GearVisibility.Held(r.transform, hand)) hidden.Add(r);
                    if (slot.Model) Include(slot.Model.transform, hand);
                    if (slot.Dresses is { } dresses) foreach (var dress in dresses) if (dress) Include(dress.transform, hand);
                }
            }
        }
        catch (Exception error)
        {
            hidden.Clear();
            gearFailed = true;
            log("Workshop gear preview unavailable: " + error);
        }
    }

    void Include(Transform root, Transform hand)
    {
        if (GearVisibility.Held(root, hand)) return;
        foreach (var item in root.GetComponentsInChildren<Renderer>(true)) if (item) hidden.Add(item);
    }

    bool sensorPass;
    internal void BeforeCamera(Camera camera, Portrait.Vision vision)
    {
        sensorPass = vision != Portrait.Vision.Visible;
        if (hidden.Count != 0 && camera.targetTexture &&
            camera.cameraType is CameraType.Game or CameraType.Preview) gear.Hide(camera, hidden, null);
    }

    internal void AfterCamera(Camera camera)
    {
        gear.Restore(camera);
        EndShading(camera);
    }
}
