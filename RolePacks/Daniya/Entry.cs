using CharacterBridge;
#if CB_CLIENT
using BepInEx;
using BepInEx.Unity.IL2CPP;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.daniya","Daniya / CharacterBridge","2.3.4")]
[BepInDependency("com.volcano.characterbridge","0.9.0")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class DaniyaEntry : BasePlugin {
 readonly RoleModule instance=new DaniyaModule();
 UnityEngine.Camera.CameraCallback before,after;
 int nightId,worldMask,frame=-1;
 readonly System.Collections.Generic.Stack<float> saved=new();
 public override void Load(){
  RoleModule.Register("Daniya",instance);
  try{
   nightId=UnityEngine.Shader.PropertyToID("_DaniyaNight");
   foreach(var name in new[]{"Terrain","StaticObject","HighPolyCollider","LowPolyCollider","Player"}){
    int layer=UnityEngine.LayerMask.NameToLayer(name);
    if(layer>=0)worldMask|=1<<layer;
   }
   before=new System.Action<UnityEngine.Camera>(BeforeCamera);
   after=new System.Action<UnityEngine.Camera>(AfterCamera);
   UnityEngine.Camera.onPreCull+=before;
   UnityEngine.Camera.onPostRender+=after;
  }catch(System.Exception error){
   Detach();
   Log.LogWarning("Daniya camera lighting unavailable: "+error.Message);
  }
 }
 void Restore(){
  while(saved.Count>0)UnityEngine.Shader.SetGlobalFloat(nightId,saved.Pop());
 }
 void BeforeCamera(UnityEngine.Camera cam){
  if(frame!=UnityEngine.Time.frameCount){Restore();frame=UnityEngine.Time.frameCount;}
  saved.Push(UnityEngine.Shader.GetGlobalFloat(nightId));
  try{
   float night=0;
   if(cam&&cam.cameraType==UnityEngine.CameraType.Game&&(cam.cullingMask&worldMask)!=0&&TOD_Sky.Instantiated){
    var sky=TOD_Sky.Instance;
    if(sky&&sky.isActiveAndEnabled)night=DaniyaLight.Twilight(sky.SunZenith);
   }
   UnityEngine.Shader.SetGlobalFloat(nightId,night);
  }catch(System.Exception error){
   Detach();
   Log.LogWarning("Daniya camera lighting disabled: "+error.Message);
  }
 }
 void AfterCamera(UnityEngine.Camera cam){
  if(saved.Count>0)UnityEngine.Shader.SetGlobalFloat(nightId,saved.Pop());
 }
 void Detach(){
  try{if(before!=null)UnityEngine.Camera.onPreCull-=before;}
  finally{
   try{if(after!=null)UnityEngine.Camera.onPostRender-=after;}
   finally{before=after=null;Restore();}
  }
 }
 public override bool Unload(){
  RoleModule.Unregister("Daniya",instance);
  Detach();
  return true;
 }
}
}
#elif UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
static class DaniyaEditorEntry {
 static DaniyaEditorEntry()=>RoleModule.Register("Daniya",new DaniyaModule());
}
#endif

internal static class DaniyaLight {
 internal static float Twilight(float zenith){
  float x=UnityEngine.Mathf.InverseLerp(78f,102f,zenith);
  return x*x*(3-2*x);
 }
}
