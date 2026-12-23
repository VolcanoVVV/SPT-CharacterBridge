using System;
using System.Diagnostics;
using BepInEx.Configuration;

namespace CharacterBridge;

internal sealed class ClientSession : IDisposable
{
    private readonly ConfigEntry<bool> enabled;
    private readonly ConfigEntry<bool> capture;
    private readonly Func<int> bundleCount;
    private readonly Action<string> log;
    private readonly RoleDiscovery discovery;
    private readonly ConfigEntry<bool> preview;
    private readonly PortraitConfiguration rendering;
    private OverviewRuntime overview;
    private WorkshopRuntime workshop;
    internal WorkshopRuntime Workshop => workshop;
    internal void AttachWorkshop(ConfigFile config)
    {
        bool save = config.SaveOnConfigSet;
        try
        {
            config.SaveOnConfigSet = false;
            rendering.Workshop = workshop = new WorkshopRuntime(config, log);
            workshop.Rendering = rendering;
        }
        finally { config.SaveOnConfigSet = save; }
    }
    internal void Draw()
    {
        workshop?.Draw();
        if (enabled.Value) workshop?.stage?.Draw();
    }
    internal void Blur()
    {
        try { workshop?.stage?.Focus(false); overview?.StopSpeech(); }
        finally { workshop?.Blur(); }
    }
    private Action end;
    private IdleSample sample;
    private bool running;
    private bool requested;
    private int initialBundles;

    internal ClientSession(ConfigFile config, Func<int> bundleCount, Action<string> log, Action end, RoleDiscovery discovery)
    {
        this.bundleCount = bundleCount;
        this.log = log;
        this.end = end;
        this.discovery = discovery;

        // Bind once and apply changes only from LateUpdate, including after a config reload.
        // Do not rewrite an existing file just because a new diagnostic was introduced.
        bool save = config.SaveOnConfigSet;
        try
        {
            config.SaveOnConfigSet = false;
            enabled = config.Bind("General", "Enabled", true, "启用 CharacterBridge 客户端。");
            preview = config.Bind("诊断", "总览绑定", true,
                "启用菜单相机中的单件、头像、混搭和完整套装预览，以及工坊角色发现。");
            rendering = new PortraitConfiguration(config);
            capture = config.Bind("诊断", "空载采样", false,
                "开启后预热 120 帧，记录 600 帧的 LateUpdate 间隔。关闭再开启可重新采样。");
        }
        finally { config.SaveOnConfigSet = save; }
        if (save && !System.IO.File.Exists(config.ConfigFilePath)) config.Save();
    }

    internal void Tick()
    {
        if (end == null) return;
        if (!enabled.Value)
        {
            if (running) Suspend();
            // Keep the shortcut so the user can re-enable the plugin. Do
            // not install preview observers or touch equipment while off.
            workshop?.Tick(null, false);
            return;
        }
        workshop?.Tick(overview, true);
        if (!running)
        {
            running = true;
            log("CharacterBridge LateUpdate active");
        }

        workshop?.TickPerformance(overview);
        discovery?.Tick();
        if (discovery != null)
        {
            bool show = preview.Value;
            if (discovery.HasVerified || workshop?.stage != null) overview ??= new OverviewRuntime(discovery, log, rendering);
            overview?.Tick(show);
            workshop?.stage?.Late();
        }
        // The sampler is dormant between captures. Resource verification runs independently.
        bool collect = capture.Value;
        if (collect != requested)
        {
            requested = collect;
            sample = null;
            if (requested)
            {
                try
                {
                    initialBundles = bundleCount();
                    sample = new IdleSample();
                    log("Idle sample started");
                }
                catch (Exception ex) { log("Idle sample unavailable: " + ex.Message); }
            }
            return;
        }

        var current = sample;
        if (current == null || !current.Record(Stopwatch.GetTimestamp())) return;
        sample = null;
        try
        {
            int finalBundles = bundleCount();
            log($"{current.Report()} SPT bundles={initialBundles}->{finalBundles}");
        }
        catch (Exception ex) { log("Idle sample failed: " + ex.Message); }
    }

    internal void Suspend()
    {
        workshop?.Suspend();
        SuspendPreview();
    }

    private void SuspendPreview()
    {
        if (!running) return;
        running = requested = false;
        overview?.Suspend();
        overview = null;
        discovery?.Suspend();
        sample = null;
        log("CharacterBridge suspended");
    }

    public void Dispose()
    {
        var finish = end;
        if (finish == null) return;
        end = null;
        try { Suspend(); }
        finally
        {
            try { workshop?.Dispose(); }
            finally { rendering.Dispose(); finish(); }
        }
    }
}
