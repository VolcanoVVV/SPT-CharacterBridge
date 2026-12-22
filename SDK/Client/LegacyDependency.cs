using BepInEx;
using BepInEx.Unity.IL2CPP;
namespace CharacterBridge {
// Dependency marker for pre-0.8.68.33 role plugins. Only BridgePlugin owns the runtime.
[BepInPlugin("volcano.characterbridge","Volcano-CharacterBridge (legacy dependency)",BridgeRelease.Version)]
[BepInDependency(BridgePlugin.Id,BridgeRelease.Version)]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class LegacyDependency : BasePlugin {
 public override void Load() {}
 public override bool Unload() => true;
}
}
