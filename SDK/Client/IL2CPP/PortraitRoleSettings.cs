using BepInEx.Configuration;
using UnityEngine;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    internal sealed partial class RoleBindings
    {
        // Only the optional Dance module can supply animation tracks for this policy.
        static bool HasDanceControls => BridgePlugin.Workshop?.stage != null;
        ConfigEntry<float> bodySize;
        internal float Size => BodySize.Normalize(bodySize.Value);
        ConfigEntry<float> pressure, deflect, pressSpeed, releaseSpeed;

        internal void BindContact(ConfigFile cfg, Profile profile, Mesh mesh)
        {
            var contact = profile.upperContact;
            if (contact == null || !contact.Valid(mesh)) return;
            if (moduleSlots.Exists(item => item.id == "compression" || item.id == "deflect"))
            {
                contact.disabled = true;
                return;
            }
            ConfigEntry<float> Slider(string key, string name, float min, float max, int order) =>
                cfg.Bind("Physics." + profile.id, key, 1f, new ConfigDescription(name,
                    new AcceptableValueRange<float>(min, max), Tag(profile, "上身接触", name, order, true)));
            pressure = Slider("compression", "受压形变", 0, 1.25f, 20);
            if (HasDanceControls) deflect = Slider("deflect", "舞蹈手臂避让", 0, 1, 19);
            pressSpeed = Slider("pressSpeed", "受压速度", .2f, 3, 18);
            releaseSpeed = Slider("releaseSpeed", "回弹速度", .2f, 3, 17);
        }

        internal void ApplyContact(UpperContactProfile contact)
        {
            if (pressure == null || contact == null) return;
            contact.pressure = float.IsFinite(pressure.Value) ? pressure.Value : 1;
            contact.correction = deflect != null && float.IsFinite(deflect.Value) ? deflect.Value : 1;
            contact.response = float.IsFinite(pressSpeed.Value) ? pressSpeed.Value : 1;
            contact.recovery = float.IsFinite(releaseSpeed.Value) ? releaseSpeed.Value : 1;
        }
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

    readonly PortraitConfiguration config;
    readonly UpperContactProfile contact;
    internal PortraitRoleSettings(PortraitConfiguration config, ConfigFile file, Profile profile, Material[] templates, Mesh mesh)
    {
        this.config = config;
        contact = profile.upperContact;
        materials = templates;
        bool save = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            optics = new OpticsConfiguration(file, profile);
            bindings = new WorkshopRuntime.RoleBindings(file, profile.id, profile.art.role, mesh);
            bindings.BindContact(file, profile, mesh);
        }
        finally { file.SaveOnConfigSet = save; }
    }

    internal void Expose(Profile profile) => bindings.Expose(profile);

    internal void Apply(Portrait fx)
    {
        optics.Refresh();
        bindings.ApplyContact(contact);
        bindings.Sync(materials, fx, true);
    }

    // Face and PMX sliders are edited while the preview stage is already
    // alive. Keep the active material and FacePose bindings in sync without
    // requiring a role reload or an editing-state transition.
    internal void Sync(Portrait fx)
    {
        bindings.Sync(materials, fx);
    }

    internal void ApplyMotion(OverviewMotion motion)
    {
        motion.Cull = config.Cull;
        motion.DistanceLod = config.Style.lod;
        motion.AdaptiveContacts = config.AdaptiveContacts;
        motion.Quality = config.Contacts;
        if (motion.Secondary is { } secondary)
        {
            secondary.CollisionQuality = config.Contacts;
            secondary.BodyGain = config.BodyGain;
            secondary.HairDrag = config.HairDrag;
        }
        motion.EyeMotion = bindings.EyeMotion;
        motion.AmbientRotation = bindings.AmbientRotation;
        bindings.ApplyIdle(motion.Presentation);
        bindings.PrepareFace(motion.Presentation, Editing);
    }
}
