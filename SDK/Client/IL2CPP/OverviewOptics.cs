using System;
using UnityEngine;

namespace CharacterBridge {
// Per-view state. Restore the previous frame before pose or role controls
// write to the same blend shapes and materials. Never sample player health.
internal sealed class OverviewOptics : IDisposable {
    readonly Rig rig;
    readonly Portrait portrait;
    readonly Action<string> report;
    EyeDriver driver;
    EyeLight light;
    internal bool Active => driver != null;
    internal float Motion => driver?.Enabled == true ? driver.state.Motion : 1;
    internal bool Lids => driver?.shade.Available == true;

    internal OverviewOptics(Rig rig, Portrait portrait, EyeSettings settings, Action<string> report,
                            PmxPlayer performance = null) {
        this.rig = rig;
        this.portrait = portrait;
        this.report = report;
        try { driver = new EyeDriver(rig.P, rig.Skin, portrait, performance, settings); }
        catch (Exception error) { Disable(error); }
    }

    internal void Restore() {
        try { driver?.Restore(); }
        catch (Exception error) { Disable(error); }
    }

    internal void Prepare(float dt, Presentation animation) {
        if (driver == null) return;
        try {
            var input = EyeSignals.Rest;
            input.preview = true;
            light = portrait.EyeSample(rig.Skin);
            driver.Prepare(dt, input, light);
            if (driver.Enabled) {
                animation.BlinkRate = driver.state.Speed;
                animation.EyeMotionStrength *= driver.state.Motion;
            }
        } catch (Exception error) { Disable(error); }
    }

    internal void Apply(float dt, Presentation animation) {
        if (driver == null) return;
        try {
            bool expression = animation.ActionId != 0 || animation.PreviewFace || animation.Face?.selected == true;
            driver.Apply(dt, light, true, expression);
        } catch (Exception error) { Disable(error); }
    }

    void Disable(Exception error) {
        Dispose();
        report?.Invoke("Overview optics disabled for " + rig.P.id + ": " + error);
    }

    public void Dispose() {
        var owned = driver;
        driver = null;
        owned?.Dispose();
    }
}
}
