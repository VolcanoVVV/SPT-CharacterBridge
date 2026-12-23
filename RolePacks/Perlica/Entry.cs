using CharacterBridge;
#if CB_CLIENT
using BepInEx;
using BepInEx.Unity.IL2CPP;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.perlica","Perlica / CharacterBridge","1.1.0")]
[BepInDependency("com.volcano.characterbridge","0.9.0")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class PerlicaEntry : BasePlugin {
 readonly RoleModule instance=new PerlicaModule();
 public override void Load()=>RoleModule.Register("Perlica",instance);
 public override bool Unload(){RoleModule.Unregister("Perlica",instance);return true;}
}
}
#elif UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
static class PerlicaEditorEntry {
 static PerlicaEditorEntry()=>RoleModule.Register("Perlica",new PerlicaModule());
}
#endif
