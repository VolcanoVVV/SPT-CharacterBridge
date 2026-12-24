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
 void EnableCulling(){
  mainThread=Environment.CurrentManagedThreadId;
  try{
   patch=new OrbitViews();
   patch.Enable();
   if(!patch.IsActive)throw new InvalidOperationException("inactive");
   owner=this;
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
  patch=null;
 }
 // Preserve every native view, including optics. The additional frustum is
 // owned by this add-on only, and never disables culling or touches props.
 void AddOrbitView(){
  try{
   if(!hideout||!danceCamera||!danceCamera.isActiveAndEnabled||FollowNative){
    RemoveOrbitView();
    return;
   }
   var snapshot=frustum.Read(danceCamera,Time.frameCount);
   if(snapshot==null)return;
   var views=Culling._views;
   if(views==null)return;
   // CollectViews may run more than once in a frame. Keep one owned view and
   // avoid appending duplicate entries while the native list is stable.
   if(orbitViewAdded&&orbitViewFrame==Time.frameCount)return;
   planes??=new Il2CppStructArray<Plane>(6);
   for(int i=0;i<6;i++)planes[i]=snapshot[i];
   extra??=new CullingView(planes,frustum.Position,true);
   extra.Position=frustum.Position;
   bool found=false;
   for(int i=0;i<views.Count;i++)
    if(views[i].Planes?.Pointer==planes.Pointer){
     views[i]=extra;found=true;break;
    }
   if(!found)views.Add(extra);
   orbitViewAdded=true;orbitViewFrame=Time.frameCount;
   if(!loggedView){
    loggedView=true;
    Log.LogInfo($"Hideout orbit visibility native={Math.Max(0,views.Count-(found?0:1))} added={(found?0:1)} camera={danceCamera.name}");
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
