using CharacterBridge;
#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
[UnityEngine.DefaultExecutionOrder(16500)]
[BepInPlugin("local.characterbridge.daniya","Daniya / CharacterBridge","2.3.4")]
[BepInDependency("com.volcano.characterbridge","0.8.68.33")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class DaniyaEntry : BaseUnityPlugin {
 readonly RoleModule instance=new DaniyaModule();
 void Awake(){
  RoleModule.Register("Daniya",instance);
 }
 void LateUpdate(){
  // Discard unpaired pre-cull events if a camera was disabled during a scene change.
  if(saved.Count>0){saved.Clear();UnityEngine.Shader.SetGlobalFloat(nightId,0f);}
 }
 int nightId;
 int worldMask;
 readonly System.Collections.Generic.Stack<float> saved=new System.Collections.Generic.Stack<float>();
 void OnEnable(){
  nightId=UnityEngine.Shader.PropertyToID("_DaniyaNight");
  worldMask=UnityEngine.LayerMask.GetMask("Terrain","StaticObject","HighPolyCollider","LowPolyCollider","Player");
  UnityEngine.Camera.onPreCull+=BeforeCamera;
  UnityEngine.Camera.onPostRender+=AfterCamera;
 }
 void BeforeCamera(UnityEngine.Camera cam){
  saved.Push(UnityEngine.Shader.GetGlobalFloat(nightId));
  float night=0;
  if(cam&&cam.cameraType==UnityEngine.CameraType.Game&&(cam.cullingMask&worldMask)!=0&&TOD_Sky.Instantiated){
   var sky=TOD_Sky.Instance;
   if(sky&&sky.isActiveAndEnabled)night=DaniyaLight.Twilight(sky.SunZenith);
  }
  UnityEngine.Shader.SetGlobalFloat(nightId,night);
 }
 void AfterCamera(UnityEngine.Camera cam){
  UnityEngine.Shader.SetGlobalFloat(nightId,saved.Count>0?saved.Pop():0f);
 }
 void OnDisable(){
  UnityEngine.Camera.onPreCull-=BeforeCamera;
  UnityEngine.Camera.onPostRender-=AfterCamera;
  saved.Clear();UnityEngine.Shader.SetGlobalFloat(nightId,0f);
 }
 void OnDestroy(){RoleModule.Unregister("Daniya",instance);}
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
