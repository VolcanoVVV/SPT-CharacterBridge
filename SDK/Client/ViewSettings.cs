using System;
using BepInEx.Configuration;
using EFT;
using EFT.CameraControl;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class Plugin {
 ConfigEntry<bool> gazeDance,gazeAll,gazeEnabled,gazeIdle,gazeMenu,gazeRaid;
 ConfigEntry<float> headGain,eyeGain,gazeSpeed;
 ConfigEntry<float> turnThreshold,turnLimit,transition;
 ConfigEntry<string> facingMode;
 ConfigEntry<bool> nativeDanceView;
 const string CameraFacing="摄像机朝向",ModelFacing="模型朝向";
 void SetupView(){
  nativeDanceView=General("动作镜头","第三人称舞蹈沿用游戏镜头",false,"仅从第三人称开舞时生效。启用后继续播放动作，暂停自动环绕、缩放和拖动，方便对照游戏原有机位。");
  transition=General("动作镜头","视角过渡时长（秒）",.42f,new ConfigDescription("进入、退出舞蹈及普通第一和第三人称切换。0 为立即切换。",new AcceptableValueRange<float>(0,1.2f)));
  facingMode=General("动作镜头","跳舞朝向",CameraFacing,new ConfigDescription("菜单和仓库朝向绘制本角色的预览镜头，战局沿用开舞时的视角。菜单中仍可拖动预览角色旋转。战局中开舞后锁定，环绕镜头不带动身体。",new AcceptableValueList<string>(CameraFacing,ModelFacing)));
  gazeEnabled=General("动作视线","启用镜头注视",true,"关闭后所有场景都还原动作朝向。自然眨眼与微动仍由角色页控制。");
  gazeIdle=General("动作视线","主界面待机注视",true,"主界面、仓库和角色预览的待机状态看向镜头。");
  gazeMenu=General("动作视线","主界面舞蹈注视",true,"主界面及角色预览播放动作时看向镜头，受跳舞总开关控制。");
  gazeRaid=General("动作视线","战局舞蹈注视",true,"战局中播放动作时看向主相机，不改变角色移动方向。");
  headGain=General("动作视线","头部跟随强度",1f,new ConfigDescription("设为零只移动眼睛。",new AcceptableValueRange<float>(0,1)));
  eyeGain=General("动作视线","眼球跟随强度",1f,new ConfigDescription("设为零只移动头部。",new AcceptableValueRange<float>(0,1)));
  gazeSpeed=General("动作视线","跟随速度",1f,new ConfigDescription("数值越小，跟随越慢。",new AcceptableValueRange<float>(.1f,5)));
  gazeDance=General("动作视线","跳舞时看向摄像机",true,"主界面和战局跳舞时注视镜头的总开关。");
  turnThreshold=General("动作视线","开始转头的夹角（度）",15f,new ConfigDescription("优先用眼球覆盖的角度。眼球行程或强度不足时由头部提前补足，仍受最大转头角度限制。",new AcceptableValueRange<float>(0,45)));
  turnLimit=General("动作视线","最大转头角度（度）",48f,new ConfigDescription("相对当前动画的额外转头上限。设为 0 只动眼睛。",new AcceptableValueRange<float>(0,75)));
  gazeAll=General("动作视线","所有场景看向摄像机",false,new ConfigDescription("包括仓库、菜单预览、战局和非舞蹈状态。开启后覆盖分场景开关，仍遵守注视总开关和转头上限。",null,new ConfigurationManagerAttributes{IsAdvanced=true}));
  occlusionMask=LayerMask.GetMask("HighPolyCollider","LowPolyCollider","Terrain","Default");
 }
 float Facing(Player actor,float cameraHeading){
  if(facingMode.Value==CameraFacing)return cameraHeading;
  foreach(var pair in layers)
   if(!pair.Key.Preview&&pair.Value.actor==actor&&pair.Key.BodyHeading.HasValue)
    return pair.Key.BodyHeading.Value;
  return Mathf.Repeat(actor.Rotation.x,360);
 }
 bool WantsAim(Rig rig,Layer layer)=>CameraGaze.Selected(gazeEnabled.Value,gazeAll.Value,rig.Preview,
    layer.view.ActionId!=0,gazeIdle.Value,gazeDance.Value,gazeMenu.Value,gazeRaid.Value);
 void HoldView(Rig rig,Layer layer,bool beforeSkin){
  if(!WantsAim(rig,layer)||layer.gaze.Held||
     rig.Skin.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)return;
  if(!layer.target.TryRead(rig.Skin,out var lens)){
   if(beforeSkin&&rig.Preview&&++layer.missingLens==90)
    Logger.LogInfo($"Lens waiting role={rig.P.id} layer={rig.Skin.gameObject.layer} head={layer.gaze.Ready}");
   return;
  }
  layer.missingLens=0;
  var g=layer.gaze;
  g.Tune(rig.P.art?.role?.performance,headGain.Value,eyeGain.Value,gazeSpeed.Value);
  if(layer.eyes?.Enabled==true)g.EyeGain*=layer.eyes.state.Motion;
  if(!g.Hold(lens,turnThreshold.Value,turnLimit.Value,Time.unscaledDeltaTime,layer.view.EyeMotionActive))return;
  if(beforeSkin&&(!layer.reported||layer.reportedRun!=layer.previewRun||layer.reportedDance!=(layer.view.ActionId!=0))){
   layer.reported=true;layer.reportedRun=layer.previewRun;layer.reportedDance=layer.view.ActionId!=0;
   Logger.LogInfo($"Lens pose role={rig.P.id} preview={rig.Preview} action={layer.view.ActionId} camera={lens.camera.name} priority={lens.priority} ortho={lens.parallel} eyes={g.HasEyes} head={g.Turn:F1} age={Time.frameCount-lens.frame}");
  }
 }
 void AimAtView(Camera cam){
  if(cam.stereoEnabled)return;
  var main=CameraManager.Instance?.Camera;
  bool overlay=cam!=main&&(cam.clearFlags==CameraClearFlags.Depth||cam.clearFlags==CameraClearFlags.Nothing);
  if(layers.Count==0&&!(hostPreview&&hostPose!=null))return;
  var parent=cam.targetTexture?cam.GetComponentInParent<EFT.UI.PlayerModelView>(true):null;
  int rank=cam.targetTexture?2:1;
  if(hostPreview&&hostPose!=null&&hostPose.Anchor&&(!parent||!poseView||parent==poseView))
   hostLens.Observe(cam,hostPose.VisiblePart,hostPose.Anchor.position+Vector3.up*.55f,hostPose.Anchor.position,parent?4:rank);
  foreach(var pair in layers){
   var rig=pair.Key;var layer=pair.Value;
   if(!rig.Showing||!rig.Skin||!rig.Anchor)continue;
   int priority=rank;
   if(rig.Preview){
    // Some third-party previews have no PlayerModelView. Use their visible
    // layer and frustum when no explicit CameraImage binding is available.
    if(Time.frameCount>=layer.lensProbe||layer.lensProbe==int.MaxValue&&!layer.ownerImage){
     layer.lensProbe=Time.frameCount+60;
     layer.ownerView=rig.Anchor.GetComponentInParent<EFT.UI.PlayerModelView>(true);
     if(!layer.ownerView)layer.ownerView=rig.Drivers[0].GetComponentInParent<EFT.UI.PlayerModelView>(true);
     layer.ownerImage=layer.ownerView?layer.ownerView.GetComponentInChildren<EFT.UI.CameraImage>():null;
     if(layer.ownerImage)layer.lensProbe=int.MaxValue;
    }
    if(parent&&layer.ownerView&&parent!=layer.ownerView)continue;
    if(layer.ownerImage&&layer.ownerImage.targetCamera==cam)priority=5;
    else if(parent&&parent==layer.ownerView)priority=4;
   }else{
    if(!WantsAim(rig,layer)||overlay||cam.cameraType==CameraType.Preview||main&&cam!=main)continue;
   }
   // Facing must work even with all gaze controls disabled.
   if(layer.target.Observe(cam,rig.Skin,layer.gaze.Focus,rig.RootTarget,priority))
    HoldView(rig,layer,false);
  }
 }

 void RestoreView(){
  RestoreLift();
  RestoreWearables();
  foreach(var layer in layers.Values){layer.magazine.Restore();layer.itemOffset.Restore();layer.leftOffset.Restore();layer.gaze.Restore();}
  orbit.Restore();pov.Restore();
 }
 // Observe externally driven POV changes without hooking another mod, setting
 // player POV, or touching the gameplay transform outside the render callbacks.
 readonly ViewTransition pov=new ViewTransition();
 Player previousActor;
 EPointOfView lastPov;
 void OrdinaryView(Camera cam){
  if(cam!=CameraManager.Instance?.Camera)return;
  var p=Local;
  if(!p||!p.PlayerBody||!Alive(p)||Busy(p)||transition.Value<=0||!Application.isFocused){
   previousActor=null;pov.Reset();return;
  }
  var mode=p.PlayerBody.PointOfView.Value;
  if(mode==EPointOfView.FreeCamera){previousActor=null;pov.Reset();return;}
  bool change=p==previousActor&&lastPov!=mode;
  if(p!=previousActor)pov.Reset();
  previousActor=p;lastPov=mode;
  pov.Render(cam,p.Position+Vector3.up*(.93f*ViewRatio(p)),occlusionMask,Time.unscaledTime,transition.Value,change);
 }
}
}
