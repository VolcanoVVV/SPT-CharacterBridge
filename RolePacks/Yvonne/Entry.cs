using CharacterBridge;
#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.yvonne","Yvonne / CharacterBridge","1.0.0")]
[BepInDependency("com.volcano.characterbridge","0.9.0")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class YvonneEntry : BepInEx.Unity.IL2CPP.BasePlugin {
 readonly RoleModule instance=new YvonneModule();
 public override void Load()=>RoleModule.Register("Yvonne",instance);
 public override bool Unload(){RoleModule.Unregister("Yvonne",instance);return true;}
}
}
#elif UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
static class YvonneEditorEntry {
 static YvonneEditorEntry()=>RoleModule.Register("Yvonne",new YvonneModule());
}
#endif
