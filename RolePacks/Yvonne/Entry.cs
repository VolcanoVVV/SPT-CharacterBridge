using CharacterBridge;
#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.yvonne","Yvonne / CharacterBridge","1.0.0")]
[BepInDependency("com.volcano.characterbridge","0.8.68.33")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class YvonneEntry : BaseUnityPlugin {
 readonly RoleModule instance=new YvonneModule();
 void Awake()=>RoleModule.Register("Yvonne",instance);
 void OnDestroy()=>RoleModule.Unregister("Yvonne",instance);
}
}
#elif UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
static class YvonneEditorEntry {
 static YvonneEditorEntry()=>RoleModule.Register("Yvonne",new YvonneModule());
}
#endif
