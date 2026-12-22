using CharacterBridge;
#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.evelyn","Evelyn / CharacterBridge","2.1.0")]
[BepInDependency("com.volcano.characterbridge","0.8.68.33")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class EvelynEntry : BaseUnityPlugin {
 readonly RoleModule module=new EvelynModule();
 void Awake()=>RoleModule.Register("Evelyn",module);
 void OnDestroy()=>RoleModule.Unregister("Evelyn",module);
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
