using System;
using System.Collections.Generic;
using EFT.UI;
using UnityEngine;

namespace CharacterBridge;

// Local, compiled adapters only. Never load code or type names from a role bundle.
// An adapter borrows a view for one lookup. Ownership stays with the native UI.
internal interface IPreviewAdapter : IDisposable
{
    PlayerModelView FindView(Component source);
    void AppearanceChanged();
}

internal sealed partial class PreviewAdapters : IDisposable
{
    readonly Action<string> log;
    readonly List<IPreviewAdapter> adapters = new();

    internal PreviewAdapters(Action<string> log)
    {
        this.log = log;
    }

    bool started;

    internal void Start()
    {
        if (started) return;
        started = true;
        try { Register(); }
        catch (Exception error) { log("Optional preview setup: " + error.Message); }
    }

    // Implement this partial method in this folder when a supported plugin exists.
    partial void Register();

    internal void Add(IPreviewAdapter adapter) => adapters.Add(adapter ?? throw new ArgumentNullException(nameof(adapter)));

    internal PlayerModelView FindView(Component source)
    {
        if (!source) return null;
        var native = source.GetComponentInParent<PlayerModelView>(true);
        if (native) return native;
        for (int i = 0; i < adapters.Count; ++i)
        {
            try
            {
                var view = adapters[i].FindView(source);
                if (view && view.isActiveAndEnabled) return view;
            }
            catch (Exception error) { Drop(i--, error); }
        }
        return null;
    }

    internal void AppearanceChanged()
    {
        for (int i = 0; i < adapters.Count; ++i)
        {
            try { adapters[i].AppearanceChanged(); }
            catch (Exception error) { Drop(i--, error); }
        }
    }

    void Drop(int index, Exception error)
    {
        var item = adapters[index];
        adapters.RemoveAt(index);
        if (error != null) log($"Disabled preview adapter {item.GetType().Name}: {error.Message}");
        try { item.Dispose(); }
        catch (Exception cleanup) { log("Preview adapter release: " + cleanup.Message); }
    }

    public void Dispose()
    {
        started = false;
        while (adapters.Count > 0) Drop(adapters.Count - 1, null);
    }
}
