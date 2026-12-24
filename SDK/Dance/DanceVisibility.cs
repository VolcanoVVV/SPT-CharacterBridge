using System;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ObjectCulling;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class DancePlugin {
 readonly OrbitFrustum frustum=new OrbitFrustum();
 bool hideout,loggedView,viewFailed;
 bool orbitViewAdded;
 int orbitViewFrame=-1;
 static DancePlugin owner;
 OrbitViews patch;
  OrbitCull cullPatch;
 int mainThread;
 Il2CppStructArray<Plane> planes;
 CullingView extra;

 [IgnoreAutoPatch]
 sealed class OrbitViews:ModulePatch {
  protected override MethodBase GetTargetMethod()=>
   AccessTools.DeclaredMethod(typeof(Culling),"CollectViews",Type.EmptyTypes);
  [PatchPostfix]
  static void Postfix(){
   var plugin=owner;
   if(plugin!=null&&plugin.hideout&&!plugin.viewFailed&&Environment.CurrentManagedThreadId==plugin.mainThread)
    plugin.AddOrbitView();
  }
 }
 [IgnoreAutoPatch]
 sealed class OrbitCull:ModulePatch {
  protected override MethodBase GetTargetMethod()=>
   AccessTools.DeclaredMethod(typeof(CullingObjects),"Cull",
    new[]{typeof(Il2CppSystem.Collections.Generic.IReadOnlyList<CullingView>),typeof(int)});
  [PatchPrefix]
  static void Prefix(){
   var plugin=owner;
   if(plugin!=null&&plugin.hideout&&!plugin.viewFailed&&Environment.CurrentManagedThreadId==plugin.mainThread)
    plugin.AddOrbitView();
  }
  [PatchPostfix]
  static void Postfix(){
   var plugin=owner;
   if(plugin!=null&&plugin.hideout&&!plugin.viewFailed&&Environment.CurrentManagedThreadId==plugin.mainThread)
    plugin.ForceAllVisible();
  }
 }
 void EnableCulling(){
  mainThread=Environment.CurrentManagedThreadId;
  try{
   patch=new OrbitViews();
   patch.Enable();
   if(!patch.IsActive)throw new InvalidOperationException("inactive");
   owner=this;
   try{
    cullPatch=new OrbitCull();
    cullPatch.Enable();
    if(!cullPatch.IsActive)throw new InvalidOperationException("cull inactive");
    Log.LogInfo("Hideout orbit culling hook active");
   }catch(Exception error){
    cullPatch=null;
    Log.LogWarning("Hideout orbit culling hook unavailable: "+error.Message);
   }
  }catch(Exception error){
   DisableCulling();
   Log.LogWarning("Hideout orbit visibility unavailable: "+error.Message);
  }
 }
 void DisableCulling(){
  ReleaseFrustum();
  if(owner==this)owner=null;
  try{if(patch?.TargetMethod!=null)patch.Disable();}
  catch(Exception error){Log.LogWarning("Orbit visibility cleanup: "+error.Message);}
  try{if(cullPatch?.TargetMethod!=null)cullPatch.Disable();}
  catch(Exception error){Log.LogWarning("Orbit culling cleanup: "+error.Message);}
  cullPatch=null;
  patch=null;
 }
 // The 5.0 culler treats its view list as a restrictive visibility set. An
 // orbit camera therefore cannot be appended as an ordinary extra view. The
 // result is angle-dependent world disappearance while the dancer turns.
 // During the short hideout dance, replace that set with one conservative
 // world-sized view. CollectViews rebuilds the native set after the dance.
 void ForceAllVisible(){
  try{Culling.ForceEnable(true);}catch(Exception error){Log.LogWarning("Orbit visibility restore skipped: "+error.Message);}
 }
 void AddOrbitView(){
  try{
   if(!hideout||!danceCamera||!danceCamera.isActiveAndEnabled||FollowNative){
    RemoveOrbitView();
    return;
   }
   var views=Culling._views;
   if(views==null)return;
   // CollectViews may run more than once in a frame. Keep one owned view and
   // avoid rebuilding the native list while it is still in conservative mode.
   // If native code rebuilt the list between callbacks, apply the replacement
   // again even within the same frame.
   if(orbitViewAdded&&orbitViewFrame==Time.frameCount&&views.Count==1&&
      views[0].Planes?.Pointer==planes?.Pointer)return;
   planes??=new Il2CppStructArray<Plane>(6);
   const float extent=100000f;
   planes[0]=new Plane(Vector3.right,new Vector3(-extent,0,0));
   planes[1]=new Plane(Vector3.left,new Vector3(extent,0,0));
   planes[2]=new Plane(Vector3.up,new Vector3(0,-extent,0));
   planes[3]=new Plane(Vector3.down,new Vector3(0,extent,0));
   planes[4]=new Plane(Vector3.forward,new Vector3(0,0,-extent));
   planes[5]=new Plane(Vector3.back,new Vector3(0,0,extent));
   extra??=new CullingView(planes,frustum.Position,true);
   extra.Position=danceCamera.transform.position;
   views.Clear();
   views.Add(extra);
   orbitViewAdded=true;orbitViewFrame=Time.frameCount;
   if(!loggedView){
    loggedView=true;
    Log.LogInfo($"Hideout orbit visibility mode=conservative extent={extent:F0} camera={danceCamera.name}");
   }
  }catch(Exception error){
   viewFailed=true;
   Log.LogWarning("Orbit visibility skipped: "+error.Message);
  }
 }
 void RemoveOrbitView(){
  if(!orbitViewAdded||planes==null)return;
  try{
   var views=Culling._views;
   if(views!=null)for(int i=views.Count-1;i>=0;i--)
    if(views[i].Planes?.Pointer==planes.Pointer)views.RemoveAt(i);
  }catch(Exception error){Log.LogWarning("Orbit view removal: "+error.Message);}
  orbitViewAdded=false;orbitViewFrame=-1;
 }
 void ReleaseFrustum(){
  frustum.Clear();
  loggedView=false;
  RemoveOrbitView();
  extra=null;
  viewFailed=false;
 }
}
}
