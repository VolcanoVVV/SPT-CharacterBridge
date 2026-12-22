using System;
using UnityEngine;
using HarmonyLib;

namespace CharacterBridge {
public sealed partial class Plugin {
 // Only this boundary knows the EFT scaler types and the propagator callback.
 void HookCameraOutput(){
  retryInputAt=0;
  try{
   hooks.Patch(AccessTools.DeclaredMethod(typeof(SSAAImpl),"OnRenderImage"),prefix:new HarmonyMethod(typeof(Plugin),nameof(Resolved)));
   scaledHook=true;PortraitLog("SSAA hook ready");Logger.LogInfo("Portrait resampling hook ready");
  }catch(Exception ex){PortraitLog("SSAA patch failed "+ex.Message);Logger.LogWarning("Resampling output unavailable: "+ex.Message);}
 }
 internal static Camera SceneCamera=>EFT.CameraControl.CameraManager.Instance?.Camera;
 internal static bool HasScaledOutput(Camera cam)=>Scaling(EFT.CameraControl.CameraManager.Instance?.SSAA)
  &&cam.TryGetComponent<SSAAImpl>(out var ssaa)&&ssaa.isActiveAndEnabled;
 float retryInputAt;
 void CameraInput(Camera cam,out bool main,out int w,out int h){
  if(Time.unscaledTime<retryInputAt){w=h=0;main=false;return;}
  try{ReadCameraInput(cam,out main,out w,out h);}
  catch(Exception ex){retryInputAt=Time.unscaledTime+5f;main=false;w=h=0;Note(ex);}
 }
 void ReadCameraInput(Camera cam,out bool main,out int w,out int h){
  w=h=0;
  main=false;
  var manager=EFT.CameraControl.CameraManager.Instance;
  main=cam==manager?.Camera||(!manager?.Camera&&cam.name=="FPS Camera");
  SSAAImpl output=null;
  bool hasOutput=scaledHook&&cam.TryGetComponent(out output)&&output.isActiveAndEnabled;
  if(main){EnterCamera(cam);WatchOutput(cam,hasOutput);}
  if(hasOutput&&(main ? !nativeFallback : Scaling(manager?.SSAA))){
   w=output.GetInputWidth();h=output.GetInputHeight();
   if(w<=0||h<=0){w=0;h=0;}
  }
 }
 static bool Scaling(SSAA s)=>s&&s.isActiveAndEnabled&&(!Mathf.Approximately(s.GetCurrentSSRatio(),1f)||s.UsesDLSSUpscaler()||s.UsesFSRUpscaler()||s.UsesFSR2Upscaler()||s.UsesFSR3Upscaler());
 static void Resolved(SSAAImpl __instance,RenderTexture __0,SSAAPropagator ____ssaaPropagator){
  var self=owner;
  if(!self||!self.enabledSetting.Value)return;
  try{
   var cam=__instance.GetComponent<Camera>();
   if(!cam)return;
   // Match SSAAImpl.OnRenderImage's actual input, even during a pipeline switch.
   // GetSourceDestination only reads the current pair. EFT owns advancing it.
   RenderTexture shared=null;
   bool propagated=____ssaaPropagator&&____ssaaPropagator.GetSourceDestination(out shared,out _);
   var dst=propagated?shared:__0;
   int w=__instance.GetInputWidth(),h=__instance.GetInputHeight(),id=cam.GetInstanceID(),applied=0;
   foreach(var pack in self.packs){
    if(pack.fx==null||!pack.fx.CompositeTo(cam,dst,w,h))continue;
    applied++;
    var size=(w,h,dst.width,dst.height);
    if(self.scaledCameras.TryGetValue(id,out var old)&&old==size)continue;
    self.scaledCameras[id]=size;
    self.Logger.LogInfo($"Portrait resolved {cam.name} / input={w}x{h} output={dst.width}x{dst.height} rect={cam.rect}");
   }
   if(self.ObserveFrames)self.frameWork.Resolved+=applied;
   self.OutputSeen(cam,dst,propagated,applied);
   if(dst&&Scaling(EFT.CameraControl.CameraManager.Instance?.SSAA))self.stage?.Background(cam,dst);
  }catch(Exception ex){self.Note(ex);}
 }
}
}
