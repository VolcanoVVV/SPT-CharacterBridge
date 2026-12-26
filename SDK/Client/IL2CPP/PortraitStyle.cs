using System;
using UnityEngine;

namespace CharacterBridge {
// A single style for all cameras. The host reads configuration on LateUpdate,
// before any camera starts recording command buffers for the frame.
internal sealed class PortraitStyle {
    internal readonly LightingRig rig = new LightingRig();
    internal bool lighting = true, distance = true, lod = true;
    internal bool adaptiveShadows;
    internal float FogGain = 1, SnowGain = 1, FarGain = 1, FarStart = 15, FarEnd = 65;
    internal float illumination = .82f, smoothing = .68f, folds = .69f, thickness = 1.45f, contrast;
    internal float width = 1.15f, opacity = .9f, blend = .72f, bulbs = .76f, contact = .65f;
    internal float transmission = .72f, line = 1, close = 1.22f, start = 2, end = 12, far;
    internal float focus = 1, shadows = .31f, softness = .56f;
    internal string quality = "清晰", mode = "自动正片叠底";
    internal uint? tint;

    internal void Apply(Shader contour, int layers) {
        Portrait.SetLighting(lighting ? rig : null);
        Portrait.FogGain = FogGain;
        Portrait.SnowGain = SnowGain;
        Portrait.FarGain = FarGain;
        Portrait.FarStart = FarStart;
        Portrait.FarEnd = FarEnd;
        Portrait.SetInkResponse(illumination, smoothing);
        Portrait.SetFoldStyle(folds, thickness, contrast);
        var color = tint is uint c
            ? new Color((c >> 24) / 255f, ((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f)
            : new Color(.57f, .425f, .53f, 1);
        Portrait.SetContour(contour, color, mode == "关闭" ? 0 : opacity, width, mode == "固定颜色");
        Portrait.SetEnvironment(blend, bulbs, contact, layers);
        Portrait.SetIllustration(transmission, line);
        Portrait.SetInkDistance(distance, close, start, end, far);
    }

    internal void Apply(Portrait fx) {
        fx.ShadowQuality = quality == "原有" ? 0 : quality == "超清" ? 2 : 1;
        fx.FaceFocus = focus;
        fx.DistanceLod = lod;
        fx.AdaptiveShadows = adaptiveShadows;
        fx.SetShadows(shadows, softness);
    }
}
}
