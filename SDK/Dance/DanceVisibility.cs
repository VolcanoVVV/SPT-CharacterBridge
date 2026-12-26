using System;
using System.Reflection;
using EFT.CameraControl;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ObjectCulling;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class DancePlugin {
 readonly OrbitFrustum frustum=new OrbitFrustum();
 static DancePlugin owner;
 OrbitViews patch;
 OrbitCameraPass cameraPatch;
 OrbitController controllerPatch;
 readonly OrbitEye eye=new OrbitEye();
 bool controllerReported;
 int mainThread;
 bool loggedView,viewFailed;
 Il2CppStructArray<Plane> planes;
 CullingView replacement,original;
 int replacedIndex=-1;

 bool OwnsOrbit => (observing||returning)&&!FollowNative&&dancer&&danceCamera&&
  dancer.PointOfView==ExpectedView&&danceCamera.isActiveAndEnabled&&danceCamera==CameraManager.Instance?.Camera;

 // PlayerCameraController samples CameraPosition before the render stack
 // builds visibility. Feed it the same eye as the final gameplay camera.
 [IgnoreAutoPatch]
 sealed class OrbitController:ModulePatch {
  protected override MethodBase GetTargetMethod()=>
   AccessTools.DeclaredMethod(typeof(PlayerCameraController),"LateUpdate",Type.EmptyTypes);
  [PatchPrefix] static void Prefix(PlayerCameraController __instance)=>Sync(__instance,true);
  [PatchPostfix] static void Postfix(PlayerCameraController __instance)=>Sync(__instance,false);
  static void Sync(PlayerCameraController controller,bool before){
   var plugin=owner;
   if(plugin==null||!plugin.InOrbit||Environment.CurrentManagedThreadId!=plugin.mainThread)return;
   try{
    if(!controller||controller.IsInSpectatorCamera||controller.Player!=plugin.dancer||
       !plugin.OwnsOrbit||controller.Camera!=plugin.danceCamera)return;
    plugin.StageDanceView();
    if(before){
     bool aligned=plugin.eye.Apply(plugin.dancer.CameraPosition,plugin.danceCamera);
     if(!plugin.controllerReported){
      plugin.controllerReported=true;
      plugin.Log.LogInfo($"Dance controller view={plugin.ExpectedView} eye={aligned} frame={Time.frameCount}");
     }
    }
   }catch(Exception e){plugin.EndDance();plugin.Note(e);}
  }
 }

 // Establish the pose before camera listeners (including scene visibility)
 // sample it. The core's own callback remains a fallback and reuses this pose.
 [IgnoreAutoPatch]
 sealed class OrbitCameraPass:ModulePatch {
  protected override MethodBase GetTargetMethod()=>
   AccessTools.DeclaredMethod(typeof(Camera),"FireOnPreCull",new[]{typeof(Camera)});
  [PatchPrefix]
  static void Prefix(Camera __0){
   var plugin=owner;
   if(plugin!=null&&plugin.InOrbit&&Environment.CurrentManagedThreadId==plugin.mainThread)
    plugin.OrbitCamera(__0);
  }
  // A camera listener may reapply a cached first-person view during
  // FireOnPreCull. Reassert the already stepped orbit at the last boundary
  // before native culling. Never update a scope, UI or spectator camera.
  [PatchPostfix, HarmonyPriority(Priority.Last)]
  static void Postfix(Camera __0){
   var plugin=owner;
   if(plugin==null||!plugin.InOrbit||Environment.CurrentManagedThreadId!=plugin.mainThread||
      __0!=plugin.danceCamera)return;
   plugin.OrbitCamera(__0);
   if(!plugin.viewFailed&&plugin.replacedIndex>=0)plugin.UpdateOrbitView();
  }
 }
 bool InOrbit=>observing||returning;

 [IgnoreAutoPatch]
 sealed class OrbitViews:ModulePatch {
  protected override MethodBase GetTargetMethod()=>
   AccessTools.DeclaredMethod(typeof(Culling),"CollectViews",Type.EmptyTypes);
  [PatchPostfix]
  static void Postfix(){
   var plugin=owner;
   if(plugin!=null&&plugin.InOrbit&&!plugin.viewFailed&&Environment.CurrentManagedThreadId==plugin.mainThread)
    plugin.UpdateOrbitView();
  }
 }
 void EnableCulling(){
  owner=this;
  mainThread=Environment.CurrentManagedThreadId;
  cameraPatch=new OrbitCameraPass();
  controllerPatch=new OrbitController();
  patch=new OrbitViews();
  foreach(var hook in new ModulePatch[]{controllerPatch,cameraPatch,patch}){
   try{
    hook.Enable();
    if(!hook.IsActive)throw new InvalidOperationException("inactive");
    Log.LogInfo("Dance visibility active "+hook.GetType().Name);
   }catch(Exception error){Log.LogWarning(hook.GetType().Name+" unavailable: "+error.Message);}
  }
 }
 void DisableCulling(){
  if(owner==this)owner=null;
  ReleaseFrustum();
  foreach(var hook in new ModulePatch[]{patch,cameraPatch,controllerPatch})
   try{if(hook?.TargetMethod!=null)hook.Disable();}
   catch(Exception error){Log.LogWarning("Orbit visibility cleanup: "+error.Message);}
  patch=null;
  cameraPatch=null;
  controllerPatch=null;
 }
 // ObjectCulling may consume a render-stack snapshot captured before the
 // camera moved. Replace only the matching view, preserving all other views,
 // distance flags and native updates. Never force the entire scene visible.
 void UpdateOrbitView(){
  try{
   RemoveOrbitView();
   if(!OwnsOrbit)return;
   var snapshot=frustum.Read(danceCamera,Time.frameCount);
   if(snapshot==null)return;
   var views=Culling._views;
   if(views==null)return;
   int index=-1;
   float best=.25f*.25f;
   for(int i=0;i<views.Count;i++){
    var pos=views[i].Position;
    float delta=Mathf.Min(Mathf.Min((pos-orbit.NativePosition).sqrMagnitude,(pos-frustum.Position).sqrMagnitude),
     (pos-danceCamera.transform.position).sqrMagnitude);
    if(delta<best){index=i;best=delta;}
   }
   if(index<0)return;
   planes??=new Il2CppStructArray<Plane>(6);
   for(int i=0;i<6;i++)planes[i]=snapshot[i];
   original=views[index];
   replacement??=new CullingView(planes,frustum.Position,original.UseDistance);
   replacement.Position=frustum.Position;
   replacement.UseDistance=original.UseDistance;
   views[index]=replacement;
   replacedIndex=index;
   if(!loggedView){
    loggedView=true;
    Log.LogInfo($"Dance visibility orbit camera={danceCamera.name} view={index}/{views.Count} distance={original.UseDistance}");
   }
  }catch(Exception error){
   viewFailed=true;
   Log.LogWarning("Orbit visibility skipped: "+error.Message);
  }
 }
 void RemoveOrbitView(){
  if(replacedIndex<0)return;
  var views=Culling._views;
  if(views!=null&&replacedIndex<views.Count&&views[replacedIndex].Planes?.Pointer==planes.Pointer)
   views[replacedIndex]=original;
  original=null;
  replacedIndex=-1;
 }
 void ReleaseFrustum(){
  controllerReported=false;
  frustum.Clear();
  loggedView=false;
  try{RemoveOrbitView();}
  catch(Exception error){Log.LogWarning("Orbit view removal: "+error.Message);}
  replacement=original=null;
  replacedIndex=-1;
  viewFailed=false;
 }
}
}
