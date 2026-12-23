using BepInEx.Configuration;
using UnityEngine;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    internal sealed partial class RoleBindings
    {
        // Only the optional Dance module can supply animation tracks for this policy.
        static bool HasDanceControls => false;
        ConfigEntry<float> bodySize;
        internal float Size => BodySize.Normalize(bodySize.Value);
        void BindSize(ConfigFile cfg, string id, string label)
        {
            bodySize = cfg.Bind("Body." + id, "Size", 1f, new ConfigDescription(
                "完整预览的等比尺寸。1 保持原模，停止拖动后更新。",
                new AcceptableValueRange<float>(BodySize.Min, BodySize.Max),
                new ConfigurationManagerAttributes { Category = label, DispName = "身体适配●尺寸倍率", Order = 125 }));
        }
    }
    internal bool Editing(string label) => opened && panel.EditingRole(label);
    internal bool Dragging => opened && panel.Capturing;
}

internal sealed class PortraitRoleSettings
{
    readonly Material[] materials;
    readonly OpticsConfiguration optics;
    readonly WorkshopRuntime.RoleBindings bindings;
    internal EyeSettings Eyes => optics.Values;
    internal float Size => bindings.Size;
    internal bool Editing;

    internal PortraitRoleSettings(ConfigFile file, Profile profile, Material[] templates, Mesh mesh)
    {
        materials = templates;
        bool save = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            optics = new OpticsConfiguration(file, profile);
            bindings = new WorkshopRuntime.RoleBindings(file, profile.id, profile.art.role, mesh);
        }
        finally { file.SaveOnConfigSet = save; }
    }

    internal void Expose(Profile profile) => bindings.Expose(profile);

    internal void Apply(Portrait fx)
    {
        optics.Refresh();
        bindings.Sync(materials, fx, true);
    }

    internal void ApplyMotion(OverviewMotion motion)
    {
        motion.EyeMotion = bindings.EyeMotion;
        motion.AmbientRotation = bindings.AmbientRotation;
        bindings.ApplyIdle(motion.Presentation);
        bindings.PrepareFace(motion.Presentation, Editing);
    }
}
