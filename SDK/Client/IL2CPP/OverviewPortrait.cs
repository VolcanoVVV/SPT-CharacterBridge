using System;
using UnityEngine;

namespace CharacterBridge {
// One owner per loaded overview clone. Toon writes the ordinary scene depth;
// Portrait captures only its visible pixels and resolves after camera effects.
internal sealed class OverviewPortrait : IDisposable {
    readonly Rig rig;
    readonly Portrait fx;
    readonly Action<string> log;
    readonly Camera.CameraCallback before, after;
    bool subscribed, disposed;
    Exception failure;
    internal int Prepared { get; private set; }
    internal int Completed { get; private set; }
    internal int Candidates { get; private set; }
    internal string Status => fx.Status;
    internal Portrait Effect => fx;
    internal Action<Camera> Observed { get; set; }

    internal OverviewPortrait(Rig rig, Shader shader, uint crc, Action<string> log) {
        if (rig == null || !rig.Preview || !rig.Showing) throw new InvalidOperationException("Missing overview rig");
        this.rig = rig;
        this.log = log;
#if CB_IL2CPP
        // Retain the exact native delegate instances for symmetric removal.
        before = new Action<Camera>(Before);
        after = new Action<Camera>(After);
#else
        before = Before;
        after = After;
#endif
        fx = new Portrait(rig.P, shader);
        try {
            fx.SetCompositeContract(crc);
            fx.Track(rig.Skin, null);
            fx.SetPreview(rig.Skin, true);
            fx.Configure(rig.P.art.gain, 1f);
            fx.SetShadows(.31f, .56f);
            subscribed = true;
            Camera.onPreCull += before;
            Camera.onPostRender += after;
        } catch {
            Dispose();
            throw;
        }
    }

    void Before(Camera camera) {
        if (disposed || failure != null) return;
        try {
            if (!camera || !rig.Skin || !rig.Showing) return;
            if ((camera.cullingMask & (1 << rig.Skin.gameObject.layer)) == 0 ||
                (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.Preview)) {
                if (fx.HasView(camera)) fx.Detach(camera);
                return;
            }
            Candidates++;
            if (Candidates == 1) {
                var target = camera.targetTexture;
                var size = "screen";
                if (target) {
                    var desc = target.descriptor;
                    size = $"{target.width}x{target.height} dimension={desc.dimension} slices={desc.volumeDepth} vr={desc.vrUsage} eye={camera.stereoActiveEye}";
                }
                var scaled = PortraitPlatform.Scaled ? $"{camera.scaledPixelWidth}x{camera.scaledPixelHeight}" : "unavailable";
                log?.Invoke($"Portrait input {rig.P.id} camera={camera.name} type={camera.cameraType} path={camera.actualRenderingPath} rect={camera.rect} pixels={camera.pixelRect} scaled={scaled} target={size} stereo={PortraitPlatform.Stereo && camera.stereoEnabled}");
            }
            if (!fx.PrepareOverview(camera)) {
                if (Candidates == 1) log?.Invoke($"Portrait skipped {rig.P.id} reason={fx.Status}");
                return;
            }
            Prepared++;
            Observed?.Invoke(camera);
            if (Prepared == 1)
                log?.Invoke($"Portrait prepared {rig.P.id} camera={camera.name} path={camera.actualRenderingPath} size={camera.pixelWidth}x{camera.pixelHeight} samples={fx.LastSamples} mode={fx.Status} draws={fx.LastDraws}");
        } catch (Exception error) { Fault(camera, error); }
    }

    void After(Camera camera) {
        if (disposed || failure != null) return;
        try {
            if (!camera || !fx.ReadWork(camera, out var bytes, out var pixels) || pixels <= 0) return;
            Completed++;
            if (Completed == 1) log?.Invoke($"Portrait post-render {rig.P.id} camera={camera.name} pixels={pixels} bufferBytes={bytes}");
        } catch (Exception error) { Fault(camera, error); }
    }

    // Don't propagate exceptions through an IL2CPP delegate or leave a partial
    // command sequence attached to the rendering camera. Report on LateUpdate.
    void Fault(Camera camera, Exception error) {
        failure = error;
        try { if (camera) fx.Detach(camera); }
        catch (Exception cleanup) { failure = new AggregateException(error, cleanup); }
    }

    internal void Tick() {
        if (disposed) return;
        if (failure != null) throw new InvalidOperationException("Portrait camera " + rig.P.id, failure);
        fx.Tick();
    }

    public void Dispose() {
        if (disposed) return;
        disposed = true;
        Observed = null;
        try {
            if (subscribed) {
                try { Camera.onPreCull -= before; }
                finally { Camera.onPostRender -= after; }
            }
        } finally { fx.Dispose(); }
    }
}
}
