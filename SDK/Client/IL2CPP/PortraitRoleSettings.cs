using System;
using BepInEx.Configuration;
using UnityEngine;

namespace CharacterBridge;

// The bundle belongs exclusively to the current load. Keep the fallback Toon
// materials and each captured Portrait material in sync with the same slider.
internal sealed class PortraitRoleSettings
{
    readonly RoleControl[] controls;
    readonly ConfigEntry<float>[] values;
    readonly ConfigEntry<float> outline;
    readonly Material[] materials;
    readonly OpticsConfiguration optics;
    internal EyeSettings Eyes => optics.Values;

    internal PortraitRoleSettings(ConfigFile file, Rig rig)
    {
        var role = rig.P.art.role;
        controls = role?.controls ?? Array.Empty<RoleControl>();
        values = new ConfigEntry<float>[controls.Length];
        materials = rig.Skin.sharedMaterials;
        bool save = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            optics = new OpticsConfiguration(file, rig.P);
            if (role?.outline is { } line)
                outline = file.Bind("Outline." + rig.P.id, "width", line.width,
                    new ConfigDescription("角色描边宽度。", new AcceptableValueRange<float>(0, line.maximum)));
            for (int i = 0; i < controls.Length; i++)
            {
                var c = controls[i];
                values[i] = file.Bind("Role." + rig.P.id, c.id, c.value,
                    new ConfigDescription(c.description ?? c.name, new AcceptableValueRange<float>(c.min, c.max)));
            }
        }
        finally { file.SaveOnConfigSet = save; }
    }

    internal void Apply(Portrait fx, OverviewMotion motion)
    {
        optics.Refresh();
        if (outline != null && float.IsFinite(outline.Value)) fx.InkPixels = outline.Value;
        for (int i = 0; i < controls.Length; ++i)
        {
            var c = controls[i];
            float value = c.Clamp(values[i].Value);
            if (c.target == "eyeMotion") { motion.EyeMotion = value; continue; }
            if (c.target == "ambientRotation") { motion.AmbientRotation = value; continue; }
            c.Apply(materials[c.slot], value);
            if (c.also != null) foreach (int index in c.also) c.Apply(materials[index], value);
            fx.SetControl(c, value);
        }
    }
}
