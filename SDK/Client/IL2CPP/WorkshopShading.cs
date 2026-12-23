using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using UnityEngine;
using Group = CharacterBridge.GearPass.Group;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    Camera painting;
    long nextReport;

    void FailShading(Exception error)
    {
        painting = null;
        paintFailed = true;
        log("Workshop gear shading disabled: " + error);
        try { paint?.Recover(); }
        catch (Exception cleanup) { log("Workshop shading cleanup: " + cleanup.Message); }
    }

    void RecoverShading()
    {
        painting = null;
        if (paint == null || paintFailed) return;
        try { paint.Recover(); }
        catch (Exception error) { FailShading(error); }
    }

    internal void CommitShading(Camera camera)
    {
        if (painting != camera) return;
        painting = null;
        try
        {
            paint.Commit();
            if ((paint.Draws > 0 && !reportedGear) || gearLogs.Value && Environment.TickCount64 >= nextReport)
            {
                reportedGear |= paint.Draws > 0;
                nextReport = Environment.TickCount64 + 4000;
                log($"Workshop gear {gearOpt.mode} draws={paint.Draws}/{gearOpt.budget} native={paint.Skipped} cache={paint.Cached} hits={paint.Hits}");
            }
        }
        catch (Exception error) { FailShading(error); }
    }

    void EndShading(Camera camera)
    {
        if (paint == null || paint.Attached == 0) return;
        try { paint.End(camera); }
        catch (Exception error) { FailShading(error); }
    }

    void ClearShading()
    {
        try { paint?.Dispose(); }
        catch (Exception error) { log("Workshop shading dispose: " + error.Message); }
        paint = null;
        painting = null;
        reportedGear = paintFailed = false;
    }

    sealed partial class Equipment
    {
        readonly List<(Renderer item, Group group, Transform root)> items = new();
        readonly HashSet<Renderer> seen = new();
        Transform lastWeapon;
        long gatherAt;
        internal Portrait effect;
        internal GearPass.Look look;

        static Renderer MeshRendererOf(Renderer item) => item.TryCast<SkinnedMeshRenderer>() ??
            (Renderer)item.TryCast<MeshRenderer>();

        void Add(Renderer source, Group group, Transform root)
        {
            if (!source || source == rig.Skin || !seen.Add(source)) return;
            var mesh = MeshRendererOf(source);
            if (mesh && Array.IndexOf(rig.Drivers, mesh) < 0) items.Add((mesh, group, root));
        }

        void Include(Transform root, Group group)
        {
            if (!root || rig.Anchor == root || rig.Anchor.IsChildOf(root)) return;
            foreach (var source in root.GetComponentsInChildren<Renderer>(true)) Add(source, group, root);
        }

        void Gather()
        {
            items.Clear();
            seen.Clear();
            lastWeapon = held;
            if (held) Include(held, Group.Weapon);
            var slots = Body.SlotViews;
            int count = slots?.Count ?? 0;
            for (int i = 0; i < count; ++i)
            {
                var slot = slots.GetByIndex(i);
                if (slot == null) continue;
                var bit = SlotBit(slot.EquipmentSlot);
                if (bit == 0 || bit == 8 || slot.EquipmentSlot == EquipmentSlot.Dogtag) continue;
                Group group = bit >= 512 ? Group.Weapon : bit <= 2 ? Group.Helmet : Group.Wear;
                if (slot.Model) Include(slot.Model.transform, group);
                if (slot.Dresses is { } dresses) foreach (var dress in dresses) if (dress) Include(dress.transform, group);
                if (slot.Renderers is { } renderers) foreach (var source in renderers) Add(source, group, null);
            }
            seen.Clear();
            gatherAt = Environment.TickCount64 + 680;
        }

        internal void Shade(Camera camera)
        {
            if (!view || !Body || view.PlayerBody != Body || !owner.gearTP.Value || owner.paintFailed ||
                !owner.gearWear.Value && !owner.gearGuns.Value || owner.gearMode.Value == GearPass.Original ||
                owner.gearMix.Value <= 0 || !camera.targetTexture) return;
            try
            {
                if (Environment.TickCount64 >= gatherAt || lastWeapon != held) Gather();
                if (items.Count == 0) return;
                if (owner.painting != camera)
                {
                    owner.paint ??= new GearPass(PortraitResources.Embedded("Gear"));
                    owner.GearOptions();
                    owner.paint.Begin(camera, owner.gearOpt.budget);
                    owner.painting = camera;
                }
                var pass = owner.paint;
                if (pass.Full || !pass.InView(rig.Skin)) return;
                pass.Subject(owner.gearOpt, look, effect.EquipmentLight(camera, rig.Skin, true), 1, false);
                foreach (var (item, group, root) in items)
                {
                    if (pass.Full) break;
                    if (group == Group.Weapon ? !owner.gearGuns.Value : !owner.gearWear.Value) continue;
                    if (!item || !ReferenceEquals(root, null) && (!root || !item.transform.IsChildOf(root))) continue;
                    var drawn = bindings.TryGetValue(item, out var binding) && binding.Display && binding.Display.enabled
                        ? binding.Display : item;
                    pass.Draw(drawn, group);
                }
            }
            catch (Exception error) { owner.FailShading(error); }
        }
    }
}
