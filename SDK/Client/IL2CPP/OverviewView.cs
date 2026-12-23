using Il2CppInterop.Runtime;
using Object = UnityEngine.Object;

namespace CharacterBridge;

internal static class OverviewView
{
    internal static EFT.UI.OverallScreen Find() =>
        Object.FindFirstObjectByType(Il2CppType.Of<EFT.UI.OverallScreen>())?.Cast<EFT.UI.OverallScreen>();

    internal static EFT.UI.PlayerModelView Read(EFT.UI.OverallScreen screen, out EFT.PlayerBody actor)
    {
        actor = null;
        if (!screen || !screen.gameObject.activeInHierarchy) return null;
        var window = screen.PlayerModelWithStatsWindow;
        var current = window ? window._playerModelView : null;
        if (!current || !current.gameObject.activeInHierarchy || !current.LoadingComplete) return null;
        var body = current.PlayerBody;
        if (!body || !body.gameObject.activeInHierarchy) return null;
        actor = body;
        return current;
    }
}
