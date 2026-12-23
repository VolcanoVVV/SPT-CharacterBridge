using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP.Configuration;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime : IDisposable
{
    // ConfigurationManager reads these fields by name. Persistent keys stay
    // separate from translated display names and the current tab.
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable = false;
        public bool HideDefaultButton, retired;
        public Action ClearFace = null;
        public Action<ConfigEntryBase> CustomDrawer;
        public string Category, DispName;
        public int Order;
        public bool? ShowRangeAsPercent, IsAdvanced = null;
    }

    internal static ConfigurationManagerAttributes Tag(Profile profile, string group, string name,
        int order = 0, bool percent = false) => new()
    {
        Category = profile.art.role?.label ?? profile.id,
        DispName = group + "●" + name,
        Order = order, ShowRangeAsPercent = percent
    };

    readonly ConfigFile Config;
    readonly Action<string> log;
    readonly Dictionary<string, string> packs = new(StringComparer.OrdinalIgnoreCase);
    readonly ConfigEntry<KeyboardShortcut> shortcut;
    readonly ConfigEntry<float> alpha, scale;
    readonly StudioPointer pointer = new();
    readonly StudioHits hits = new();
    StudioPanel panel;
    bool requested, opened, blockedClick, painted, oldVisible, ime, inputFault;
    int closedFrame = -1;
    bool observerFailed;
    CursorLockMode oldLock;
    IMECompositionMode oldIME;
    Func<bool> configShown;
    Action<bool> showConfig;

    internal WorkshopRuntime(ConfigFile cfg, Action<string> log)
    {
        Config = cfg;
        this.log = log;
        StudioPanel.BindStudio(cfg, () => requested = true, out alpha, out scale, out shortcut);
        closet.refresh = RefreshOutfits;
        closet.voices = id => Queue(id == null ? "list" : "voice", id);
        closet.apply = id => Queue("outfit", id);
        SetupGear();
        SetupDiagnostics();
        SetupLightPanel();
        SetupCompatibility();
        SetupFoundation();
    }

    bool diagnosticsEnabled, diagnosticsFailed;

    void ResetDiagnostics()
    {
        if (!diagnosticsEnabled) return;
        diagnosticsEnabled = showFoundation = compatibilityOpen = false;
        if (lastLighting)
        {
            Portrait.CompareV2 = false;
            Portrait.ObserveLight = null;
            lastLighting = false;
        }
        StopDiagnostics();
    }

    void DiagnosticFault(Exception error)
    {
        diagnosticsFailed = true;
        ResetDiagnostics();
        log("Workshop diagnostics disabled until re-enabled: " + error);
    }

    internal bool Opened => opened;
    internal bool Register(Profile p)
    {
        if (packs.ContainsKey(p.id)) return false;
        var label = p.art.role?.label ?? p.id;
        RegisterTuning(p.id, label);
        packs.Add(p.id, label);
        ControlVersion++;
        log($"Workshop role {p.id} controls={p.art.role?.controls?.Length ?? 0}");
        return true;
    }

    void FindConfigWindow()
    {
        if (configShown != null || !IL2CPPChainloader.Instance.Plugins.TryGetValue(
            "com.bepis.bepinex.configurationmanager", out var plugin) || plugin.Instance == null) return;
        var prop = plugin.Instance.GetType().GetProperty("DisplayingWindow");
        if (prop?.GetGetMethod() == null || prop.GetSetMethod() == null) return;
        configShown = prop.GetMethod.CreateDelegate<Func<bool>>(plugin.Instance);
        showConfig = prop.SetMethod.CreateDelegate<Action<bool>>(plugin.Instance);
    }

    static bool TypingInGame()
    {
        var system = EventSystem.current;
        var obj = system ? system.currentSelectedGameObject : null;
        return obj && (obj.GetComponent("TMP_InputField") || obj.GetComponent("InputField"));
    }

    void Open(string focus)
    {
        Attach();
        FindConfigWindow();
        if (configShown?.Invoke() == true) showConfig(false);
        var save = Config.SaveOnConfigSet;
        try
        {
            Config.SaveOnConfigSet = false;
            panel ??= new StudioPanel(Config, alpha, scale, shortcut);
        }
        finally { Config.SaveOnConfigSet = save; }
        oldLock = Cursor.lockState;
        oldVisible = Cursor.visible;
        pointer.Reset();
        opened = true;
        painted = blockedClick = false;
        panel.SwitchRole = label =>
        {
            var row = closet.rows.Find(x => x.label == label && x.reason == null);
            if (row != null) Queue("outfit", row.id);
        };
        panel.closet = closet;
        panel.Open(focus);
        RefreshOutfits();
        try
        {
            oldIME = Input.imeCompositionMode;
            Input.imeCompositionMode = IMECompositionMode.On;
            ime = true;
        }
        catch (Exception error) { log("Workshop IME unavailable: " + error.Message); }
        log("Workshop open, roles=" + packs.Count + " settings=" + Config.Count);
    }

    internal void Tick(OverviewRuntime overview, bool enabled)
    {
        if (inputFault) return;
        try
        {
            SyncControls();
            FlushTuning(false);
            if (enabled)
            {
                if (!observerFailed) ObserveMenus();
                UpdateGear();
                if (!diagnosticsFailed)
                {
                    try
                    {
                        if (!diagnosticsEnabled)
                        {
                            diagnosticsEnabled = true;
                            if (showLighting.Value) ResetLightPanel();
                        }
                        DiagnosticTick();
                        FoundationTick(overview);
                        CompatibilityTick();
                        LightPanelTick();
                    }
                    catch (Exception error) { DiagnosticFault(error); }
                }
            }
            if (opened || pending != null || queued != null) TickOutfits();
            if (blockedClick && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
            {
                blockedClick = false;
                closedFrame = Time.frameCount;
            }
            bool toggle = requested || (!(panel?.Editing ?? false) && shortcut.Value.IsDown());
            if (!opened && !toggle) return;
            if (!Application.isFocused) return;
            if (toggle)
            {
                if (!requested && !opened && TypingInGame()) return;
                requested = false;
                if (opened) panel.Close();
                else Open(overview?.FocusRole);
            }
            if (!opened) return;
            if (configShown?.Invoke() == true) { Close(); return; }
            panel.Step(Time.unscaledDeltaTime);
            if (!panel.Visible) { Close(); return; }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        catch (Exception e) { Fault(e); }
    }

    internal void Draw()
    {
        if (diagnosticsEnabled &&
            (ObserveFrames || noticeUntil > 0 || showLighting.Value || showFoundation || compatibilityOpen) &&
            Event.current.type == EventType.Repaint)
        {
            if (noticeUntil > 0 && Time.unscaledTime >= noticeUntil) noticeUntil = 0;
            var color = GUI.color;
            try
            {
                DiagnosticOverlay();
                LightPanelGUI();
                FoundationGUI();
                CompatibilityGUI();
            }
            catch (Exception error) { DiagnosticFault(error); }
            finally { GUI.color = color; }
        }
        if (!opened) return;
        try
        {
            panel.Draw(!OwnsPointer());
            if (!painted && Event.current.type == EventType.Repaint)
            {
                painted = true;
                log($"Workshop repaint {Screen.width}x{Screen.height}");
            }
        }
        catch (Exception error) { Fault(error); }
    }

    void Fault(Exception error)
    {
        log("Workshop disabled until re-enabled: " + error);
        try { Suspend(); }
        finally { inputFault = true; }
    }

    internal void Blur()
    {
        blockedClick = false;
        pointer.Reset();
        if (opened) panel.CancelInput();
    }

    void Close()
    {
        requested = false;
        if (!opened) return;
        opened = false;
        closedFrame = Time.frameCount;
        pointer.Reset();
        panel.Hide();
        if (ime)
        {
            ime = false;
            try { Input.imeCompositionMode = oldIME; }
            catch (Exception error) { log("Workshop IME restore: " + error.Message); }
        }
        if (configShown?.Invoke() != true)
        {
            Cursor.lockState = oldLock;
            Cursor.visible = oldVisible;
        }
        blockedClick = Input.GetMouseButton(0) || Input.GetMouseButton(1);
        log("Workshop closed");
    }

    internal void Suspend()
    {
        ResetDiagnostics();
        diagnosticsFailed = false;
        Close();
        blockedClick = inputFault = false;
        observedCapture = false;
        closedFrame = -1;
        Detach();
        StopMenus();
        FlushTuning(true);
        gear.Restore();
        ClearShading();
        hidden.Clear();
        gearFailed = false;
        gearAt = 0;
    }

    public void Dispose()
    {
        Suspend();
        ReleaseControls();
        foreach (var values in tuning.Values) values.Dispose();
        tuning.Clear();
        panel?.Dispose();
    }
}
