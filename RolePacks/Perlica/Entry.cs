using CharacterBridge;
#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.perlica","Perlica / CharacterBridge","1.1.0")]
[BepInDependency("com.volcano.characterbridge","0.8.68.33")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class PerlicaEntry : BaseUnityPlugin {
 readonly RoleModule instance=new PerlicaModule();
 void Awake()=>RoleModule.Register("Perlica",instance);
 void OnDestroy()=>RoleModule.Unregister("Perlica",instance);
}
}
#elif UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
static class PerlicaEditorEntry {
 static PerlicaEditorEntry()=>RoleModule.Register("Perlica",new PerlicaModule());
}
#endif
