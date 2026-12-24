using System;
using UnityEngine;

namespace CharacterBridge {
internal sealed class GazeSettings {
    internal bool enabled = true, idle = true, all;
    internal float head = 1, eyes = 1, speed = 1, threshold = 15, limit = 48, rebound = 1;
}

// Observe only cameras already accepted by the overview Portrait pass.
// Pin through every pass, then unwind in reverse order before UpdatePose.
internal sealed class OverviewGaze : IDisposable {
    readonly Rig rig;
    readonly GazeSettings settings;
    readonly VisualTarget target = new VisualTarget();
    readonly Action<string> report;
    CameraGaze gaze;
    bool selected, micro;
    float delta, gain;
    internal bool Held => gaze?.Held == true;
    internal bool Ready => gaze?.Ready == true;
    internal float Turn => gaze?.Turn ?? 0;

    internal OverviewGaze(Rig rig, GazeSettings settings, Action<string> report) {
        this.rig = rig;
        this.settings = settings;
        this.report = report;
        var role = rig.P.art?.role;
        try { gaze = new CameraGaze(rig.Skin, role?.gaze, role?.performance?.eyes); }
        catch (Exception error) { Disable(error); }
    }

    internal void Restore() {
        selected = false;
        if (gaze == null) return;
        try {
            gaze.Restore();
            gaze.recoil?.Restore();
        } catch (Exception error) { Disable(error); }
    }

    internal void Step(float dt, bool keepMicro, float eyeGain, bool dancing = false, bool follow = false) {
        if (!Ready) return;
        try {
            gaze.recoil?.Step(dt, settings.rebound);
            selected = CameraGaze.Selected(settings.enabled, settings.all, rig.Preview, dancing, settings.idle, follow, true, true);
            if (!selected) { target.Reset(); return; }
            delta = dt;
            micro = keepMicro;
            gain = eyeGain;
            Hold();
        } catch (Exception error) { Disable(error); }
    }

    internal void Observed(Camera camera) {
        if (!selected || !Ready) return;
        try {
            // A backbuffer camera is the final image seen by the player. Give
            // it precedence over pooled portrait textures from the same frame.
            int priority = camera.targetTexture ? 2 :
                camera.cameraType == CameraType.Game ? 3 : 1;
            if (target.ObservePrepared(camera, rig.Skin, gaze.Focus, rig.RootTarget, priority))
                Hold();
        } catch (Exception error) { Disable(error); }
    }

    void Hold() {
        if (gaze.Held || !target.TryRead(rig.Skin, out var lens)) return;
        gaze.Tune(rig.P.art?.role?.performance, settings.head, settings.eyes, settings.speed);
        gaze.EyeGain *= gain;
        gaze.Hold(lens, settings.threshold, settings.limit, delta, micro);
    }

    void Disable(Exception error) {
        Dispose();
        report?.Invoke("Overview gaze disabled for " + rig.P.id + ": " + error);
    }

    public void Dispose() {
        selected = false;
        target.Reset();
        var owned = gaze;
        gaze = null;
        try { owned?.Restore(); }
        finally { owned?.recoil?.Reset(); }
    }
}
}
