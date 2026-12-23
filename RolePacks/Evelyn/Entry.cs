using CharacterBridge;
#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.evelyn","Evelyn / CharacterBridge","2.1.0")]
[BepInDependency("com.volcano.characterbridge","0.9.0")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class EvelynEntry : BepInEx.Unity.IL2CPP.BasePlugin {
 readonly RoleModule module=new EvelynModule();
 public override void Load()=>RoleModule.Register("Evelyn",module);
 public override bool Unload(){RoleModule.Unregister("Evelyn",module);return true;}
}
}
#elif UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
static class EvelynEditorEntry {
 static EvelynEditorEntry(){
  if(!(System.Environment.GetEnvironmentVariable("CB_SNAPSHOT")??"").StartsWith("Before"))
   RoleModule.Register("Evelyn",new EvelynModule());
 }
}
#endif
