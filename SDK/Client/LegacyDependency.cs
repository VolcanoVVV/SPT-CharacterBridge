using BepInEx;
namespace CharacterBridge {
// Dependency marker for pre-0.8.68.33 role plugins. Only Plugin owns the runtime.
[BepInPlugin("volcano.characterbridge","Volcano-CharacterBridge (legacy dependency)",BridgeRelease.Version)]
[BepInDependency("com.volcano.characterbridge",BridgeRelease.Version)]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class LegacyDependency : BaseUnityPlugin {}
}
