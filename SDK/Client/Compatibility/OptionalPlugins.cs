using System;
using BepInEx.Unity.IL2CPP;

namespace CharacterBridge;

internal static class OptionalPlugins
{
    internal static bool RequiresBodySync =>
        IL2CPPChainloader.Instance?.Plugins.ContainsKey("com.fika.core") == true;

    internal static bool ExternalEyewear =>
        IL2CPPChainloader.Instance?.Plugins.ContainsKey("volcano.previewlens") == true;

    internal static object ConfigWindow()
    {
        var chain = IL2CPPChainloader.Instance;
        return chain != null && chain.Plugins.TryGetValue("com.bepis.bepinex.configurationmanager", out var plugin)
            ? plugin.Instance : null;
    }
}

// Only discover on workshop open. No dependency on the plugin's assembly or version.
internal sealed class ExternalWindow
{
    readonly Action<string> log;
    Func<bool> visible;
    Action<bool> show;
    bool disabled;

    internal ExternalWindow(Action<string> log) => this.log = log;

    internal bool Visible
    {
        get
        {
            try { return visible?.Invoke() == true; }
            catch (Exception error) { Disable(error); return false; }
        }
    }

    internal void YieldToWorkshop(Func<object> find)
    {
        if (disabled) return;
        try
        {
            if (visible == null)
            {
                var instance = find();
                if (instance == null) return;
                var property = instance.GetType().GetProperty("DisplayingWindow");
                if (property?.PropertyType != typeof(bool) || property.GetGetMethod() == null ||
                    property.GetSetMethod() == null || property.GetIndexParameters().Length != 0)
                    throw new MissingMemberException("DisplayingWindow");
                show = property.SetMethod.CreateDelegate<Action<bool>>(instance);
                visible = property.GetMethod.CreateDelegate<Func<bool>>(instance);
            }
            if (Visible) show(false);
        }
        catch (Exception error) { Disable(error); }
    }

    void Disable(Exception error)
    {
        Reset();
        disabled = true;
        log("External configuration window unavailable: " + error.Message);
    }

    internal void Reset()
    {
        visible = null;
        show = null;
        disabled = false;
    }
}
