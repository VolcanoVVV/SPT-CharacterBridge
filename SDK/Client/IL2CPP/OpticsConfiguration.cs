using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace CharacterBridge;

// Own the readers only for the lifetime of a view. Subscribing each reader to
// ConfigFile would retain all old profiles, meshes and settings on re-entry.
internal sealed class OpticsConfiguration
{
    readonly List<Action> readers = new();
    internal readonly EyeSettings Values;

    internal OpticsConfiguration(ConfigFile file, Profile profile, EyeSettings initial = null)
    {
        Values = initial ?? new EyeSettings();
        string section = "Optics." + profile.id;
        var eyes = Values;
        var layout = profile.optics;
        var enabled = file.Bind(section, "enabled", true, new ConfigDescription("启用眼部材质、目影与动态眼神。",
            null, WorkshopRuntime.Tag(profile, "眼部", "启用眼部效果")));
        readers.Add(() => eyes.enabled = enabled.Value);
        void Slider(string key, string label, float initial, Action<float> set, float max = 1, float min = 0)
        {
            var entry = file.Bind(section, key, initial,
                new ConfigDescription(label, new AcceptableValueRange<float>(min, max),
                    WorkshopRuntime.Tag(profile, "眼部", label)));
            readers.Add(() => set(float.IsFinite(entry.Value) ? entry.Value : initial));
        }

        // The dynamic reactions are actor controls and don't require a specific material layout.
        Slider("reaction", "强光反应", 1, x => eyes.reaction = x);
        Slider("focus", "开镜专注", 1, x => eyes.focus = x);
        Slider("sprint", "奔跑反应", 1, x => eyes.breath = x);
        Slider("hit", "受击反应", 1, x => eyes.flinch = x);
        Slider("fatigue", "疲劳与脱水", 1, x => eyes.tired = x);
        if (layout == null) return;
        bool receiver = layout.lids?.Ready == true;
        if (receiver && layout.shadow < 0)
        {
            var mode = file.Bind(section, "shadowMode", "自动", new ConfigDescription("目影模式",
                new AcceptableValueList<string>("自动", "原生目影", "Shader 目影", "混合目影"),
                WorkshopRuntime.Tag(profile, "眼部", "目影模式")));
            readers.Add(() => eyes.mode = mode.Value switch
            {
                "原生目影" => EyeShadowMode.Native,
                "Shader 目影" => EyeShadowMode.Shader,
                "混合目影" => EyeShadowMode.Hybrid,
                _ => EyeShadowMode.Automatic
            });
            var tint = file.Bind(section, "shadowColor", "", new ConfigDescription(
                "程序目影透光颜色，使用 RGB 十六进制。留空使用原色。", null, WorkshopRuntime.Tag(profile, "眼部", "目影颜色")));
            readers.Add(() =>
            {
                var c = PortraitConfiguration.ColorValue(tint.Value);
                eyes.shadowColor = c is uint value
                    ? new Color((value >> 24) / 255f, ((value >> 16) & 255) / 255f, ((value >> 8) & 255) / 255f)
                    : new Color(.32f, .23f, .36f);
            });
            Slider("cover", "覆盖高度", eyes.coverage, x => eyes.coverage = x);
            Slider("blur", "边缘柔和度", eyes.softness, x => eyes.softness = x);
            Slider("arc", "眼睑弧度", eyes.curve, x => eyes.curve = x);
            Slider("offset", "纵向偏移", eyes.offset, x => eyes.offset = x, min: -1);
            if (layout.lids.Iris) Slider("irisShade", "虹膜受影", eyes.irisShadow, x => eyes.irisShadow = x);
            if (layout.lids.White) Slider("whiteShade", "眼白受影", eyes.whiteShadow, x => eyes.whiteShadow = x);
            Slider("guard", "高光保护", eyes.highlightGuard, x => eyes.highlightGuard = x);
            Slider("socket", "眼窝遮蔽", eyes.socket, x => eyes.socket = x);
            Slider("sphere", "眼球球面明暗", eyes.sphere, x => eyes.sphere = x);
            Slider("lash", "睫毛投影", eyes.lash, x => eyes.lash = x);
            Slider("tear", "下睑湿润高光", eyes.tear, x => eyes.tear = x);
            if (layout.Has(EyePart.Iris))
            {
                Slider("depth", "虹膜视差深度", eyes.depth, x => eyes.depth = x);
                Slider("bend", "角膜折射", eyes.bend, x => eyes.bend = x);
            }
        }
        if (layout.OwnsOpacity(profile) || receiver && layout.shadow < 0)
            Slider("eyeShadowOpacity", "目影不透明度", layout.shadow < 0 ? .32f : layout.opacity, x => eyes.opacity = x);
        if (layout.shadow >= 0 || receiver)
        {
            Slider("shadowTint", "目影色调", 0, x => eyes.shadowTint = x, min: -1);
            Slider("shade", "动态目影", eyes.shade, x => eyes.shade = x);
        }
        if (layout.Has(EyePart.White))
        {
            Slider("whiteGain", "眼白亮度", 1, x => eyes.white = x, 1.6f);
            Slider("whiteChroma", "眼白饱和度", 1, x => eyes.whiteChroma = x, 2);
        }
        if (layout.Has(EyePart.Iris))
        {
            Slider("irisGain", "虹膜亮度", 1, x => eyes.iris = x, 1.8f);
            Slider("irisChroma", "虹膜饱和度", 1, x => eyes.irisChroma = x, 2);
            Slider("cornea", "角膜反光", eyes.cornea, x => eyes.cornea = x);
        }
        if (layout.Has(EyePart.Light)) Slider("glint", "原画高光亮度", 1, x => eyes.glint = x, 2);
        if (layout.Has(EyePart.Light) || layout.Has(EyePart.Iris))
            Slider("catchlight", "动态高光", eyes.catchlight, x => eyes.catchlight = x);
        if (layout.Has(EyePart.Lash)) Slider("liner", "睫毛与眼线明度", 1, x => eyes.liner = x, 2);
        if (layout.Has(EyePart.BrowShade)) Slider("brow", "眉睫阴影明度", 1, x => eyes.brow = x, 2);
    }

    internal void Refresh()
    {
        foreach (var read in readers) read();
    }
}
