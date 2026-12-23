using CharacterBridge;
using EFT.UI;
using UnityEngine;

internal static class IntegrationTests
{
    sealed class Window
    {
        public bool DisplayingWindow { get; set; }
    }

    sealed class Broken
    {
        public bool DisplayingWindow { get => true; set => throw new InvalidOperationException(); }
    }

    sealed class Adapter : IPreviewAdapter
    {
        public bool Broken;
        public int Updated, Released;
        public PlayerModelView FindView(Component source) => null;
        public void AppearanceChanged()
        {
            Updated++;
            if (Broken) throw new InvalidOperationException();
        }
        public void Dispose()
        {
            Released++;
            if (Broken) throw new InvalidOperationException();
        }
    }

    static void Check(bool ok)
    {
        if (!ok) throw new Exception("Optional integration leaked state or disrupted native workshop");
    }

    public static void Run()
    {
        var log = new List<string>();
        var external = new ExternalWindow(log.Add);
        external.YieldToWorkshop(() => null);
        Check(!external.Visible && log.Count == 0);
        var config = new Window { DisplayingWindow = true };
        external.YieldToWorkshop(() => config);
        Check(!config.DisplayingWindow);
        config.DisplayingWindow = true;
        Check(external.Visible);
        external.Reset();
        external.YieldToWorkshop(() => new object());
        external.YieldToWorkshop(() => throw new Exception());
        Check(!external.Visible && log.Count == 1);
        external.Reset();
        external.YieldToWorkshop(() => new Broken());
        Check(!external.Visible && log.Count == 2);
        external.Reset();
        external.YieldToWorkshop(() => config);
        Check(!config.DisplayingWindow);
        using var previews = new PreviewAdapters(log.Add);
        previews.Start();
        previews.AppearanceChanged();
        var bad = new Adapter { Broken = true };
        var good = new Adapter();
        previews.Add(bad);
        previews.Add(good);
        previews.AppearanceChanged();
        previews.AppearanceChanged();
        previews.Dispose();
        previews.Dispose();
        previews.Start();
        previews.AppearanceChanged();
        Check(bad.Updated == 1 && bad.Released == 1 && good.Updated == 2 && good.Released == 1 && log.Count == 4);
        Console.WriteLine("PASS optional adapters absent, changed, throwing, suspended and re-enabled");
    }
}
