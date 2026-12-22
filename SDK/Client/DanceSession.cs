using System;
using System.Collections.Generic;
using EFT;
using EFT.CameraControl;
using EFT.InputSystem;
using UnityEngine;

namespace CharacterBridge {
public static class DanceInput {
 public static bool Interrupt(List<ECommand> commands,float[] values,bool scrolling=false){
  // Preserve the public signature for input adapters built against 0.8.
  // Only translated stance commands count, regardless of keyboard layout.
  if(commands!=null)foreach(var c in commands)
   if(c==ECommand.Jump||c==ECommand.ToggleDuck||c==ECommand.ToggleProne)return true;
  return false;
 }
 // Keep the 0.8 adapter signature. Mouse buttons belong to UI and camera
 // control. Only explicit stance commands can interrupt during playback.
 public static bool Cancel(bool leftDown,bool rightDown,bool guarded,List<ECommand> commands)
  =>!guarded&&Interrupt(commands,null);
 // Wheel/camera ownership can begin between a movement press and its release.
 // Forward release edges even while swallowing gameplay starts and movement axes.
 internal static void KeepMovementEnds(List<ECommand> source,List<ECommand> target){
  int count=0;
  if(source!=null)for(int i=0;i<source.Count;i++){
   var command=source[i];
   if(command!=ECommand.VaultingEnd&&command!=ECommand.EndSprinting)continue;
   if(count<target.Count)target[count]=command;
   else target.Add(command);
   count++;
  }
  if(target.Count>count)target.RemoveRange(count,target.Count-count);
 }
 public static Vector2 Look(float[] values){
  if(values==null||values.Length<6)return Vector2.zero;
  return new Vector2(values[(int)EAxis.TurnX]+values[(int)EAxis.LookX],values[(int)EAxis.TurnY]+values[(int)EAxis.LookY]);
 }
}

public sealed partial class Plugin {
 readonly DanceOrbit orbit=new DanceOrbit();
 readonly DanceBody visibility=new DanceBody();
 readonly HeldVisuals stowed=new HeldVisuals();
 Player dancer;
 PlayerBody body;
 EPointOfView previousView;
 Vector3 origin;
 bool observing,returning,inputReady,previewOnly;
 float progress;
 int occlusionMask,startFrame,lookFrame=-1;
 float startedDance;
 Camera danceCamera,lastView;
 int viewFrame=-2;
 float viewHeading;
 void RememberView(Camera cam){
  if(!enabledSetting.Value||!cam||cam.cameraType!=CameraType.Game||cam!=CameraManager.Instance?.Camera)return;
  lastView=cam;viewFrame=Time.frameCount;
  viewHeading=DanceOrbit.Heading(cam.transform.rotation);
 }
 static Player Local=>Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
 static bool Alive(Player p)=>p&&p.HealthController!=null&&p.HealthController.IsAlive;
 // IsVaultingPressed records a key press. It can outlive the animation.
 // Gate playback only on actual movement/interaction state.
 static string BusyReason(Player p){
  if(p.IsInventoryOpened)return "inventory";
  if(p.HandsController?.IsAiming==true)return "aim";
  if(p.IsSprintEnabled)return "sprint";
  if(p.MovementContext!=null&&p.MovementContext.PlayerAnimatorGetIsVaulting())return "vault";
  return null;
 }
 static bool Busy(Player p)=>BusyReason(p)!=null;
 bool focusGuard;
 int focusFrame=-1;
 bool WantsStop(List<ECommand> commands){
  bool chord=(Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))&&
             (Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt))&&Input.GetKey(KeyCode.A)||
             (Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))&&
             (Input.GetKey(KeyCode.LeftWindows)||Input.GetKey(KeyCode.RightWindows))&&Input.GetKey(KeyCode.S);
  bool guarded=Time.frameCount==startFrame||pressing||blockedClick||blockFrame==Time.frameCount||
               !Application.isFocused||focusGuard||focusFrame==Time.frameCount||PanelBlocks||ConfigShown||chord;
  return DanceInput.Cancel(false,false,guarded,commands);
 }
 Emote activeMove;
 bool previewFromWheel;
 // A menu PlayerModelView may outlive a world, or coexist with a cached
 // MainPlayer. Only a bound local gameplay rig can take over its preview.
 bool HasWorldRig(Player player){
  if(!player)return false;
  foreach(var pair in layers)if(!pair.Key.Preview&&pair.Value.actor==player)return true;
  return false;
 }
 void ChooseAction(int id,DanceState join=default,Emote offeredMove=null){
  var move=offeredMove??Match(selectedPack,id);
  if(move==null){Logger.LogWarning($"Emote missing id={id} role={selectedPack?.p.id}");return;}
  if(id==ActionBus.Current){EndDance(true);return;}
  var p=Local;
  bool menu=offeredMove==null&&wheelPreview;
  bool native=offeredMove==null&&selectedPack==hostActions;
  if(menu||!p||p.IsInventoryOpened){
   if(observing||returning)EndDance();
   if(native){
    if(!menu||!StartHost(move,true)){EndDance();return;}
   }else ReleaseHost();
   previewFromWheel=menu&&(!p||!p.IsInventoryOpened);
   previewOnly=true;activeMove=move;startFrame=Time.frameCount;
   if(native)ActionBus.StartDisplay(move,true);else ActionBus.Start(move,true,default);
   Logger.LogInfo($"Emote preview start id={id} run={ActionBus.Playing.run} menu={menu}");
   return;
  }
  var blocked=!inputReady?"input":!Alive(p)?"actor":!p.PlayerBody?"body":
    !CameraManager.Instance?.Camera?"camera":BusyReason(p);
  if(blocked!=null){Logger.LogInfo($"Emote skip id={id} state={blocked}");return;}
  previewOnly=false;
  // The gameplay transform may already be restored by the time the wheel commits.
  var camera=CameraManager.Instance.Camera;
  float heading=lastView==camera&&Time.frameCount-viewFrame<=1?viewHeading:
                observing?orbit.yaw:DanceOrbit.Heading(camera.transform.rotation);
  heading=Facing(p,heading);
  // The return blend owns the old camera and its hidden renderers, never
  // the next playback. Resume only when all owners still match.
  if(returning&&(p!=dancer||p.PlayerBody!=body||camera!=danceCamera||body.PointOfView.Value!=previousView))
   FinishView();
  if(returning){
   returning=false;observing=true;origin=p.Position;
   stowed.Refresh(p.HandsController?.ControllerGameObject);
  }
  if(observing){
   startFrame=Time.frameCount;startedDance=Time.unscaledTime;lookFrame=-1;
  }
  if(!observing){
   previousActor=null;pov.Reset();progress=0;
   dancer=p;body=p.PlayerBody;previousView=body.PointOfView.Value;
   if(previousView==EPointOfView.FreeCamera){body=null;dancer=null;return;}
   observing=true;startFrame=Time.frameCount;startedDance=Time.unscaledTime;
   try{
    origin=p.Position;danceCamera=CameraManager.Instance.Camera;

    orbit.Start(heading);
    foreach(var part in body.BodySkins){
     if(part.Key!=EBodyModelPart.Body&&part.Key!=EBodyModelPart.Head&&part.Key!=EBodyModelPart.Hands)continue;
     if(part.Value)foreach(var r in part.Value.GetRenderers())visibility.Show(r,part.Key==EBodyModelPart.Hands);
    }
    stowed.Set(p.HandsController?.ControllerGameObject);
    next=0;
    Logger.LogInfo("Emote orbit start from "+previousView);
   }catch(Exception error){EndDance();Note(error);return;}
  }
  if(native){
   if(!StartHost(move,false)){EndDance();return;}
  }else ReleaseHost();
  activeMove=move;
  if(native)ActionBus.StartDisplay(move,false,heading);else ActionBus.Start(move,false,join,heading);
  Logger.LogInfo($"Emote {id} facing={heading:F1} actor={p.Rotation.x:F1}");
 }
 void FinishView(){
  if(observing||returning){
   observing=returning=false;progress=0;lastView=null;
   body=null;dancer=null;danceCamera=null;next=0;
   try{StopRenderedView();}catch(Exception e){Note(e);}
   try{stowed.Restore();}catch(Exception e){Note(e);}
   try{
    visibility.Restore();
   }catch(Exception e){Note(e);}
   Logger.LogInfo("Emote orbit end");
  }
 }
 void EndDance(bool ease=false){
  if(previewOnly)Logger.LogInfo($"Emote preview stop id={ActionBus.Current} run={ActionBus.Playing.run}");
  else if(observing)Logger.LogInfo($"Emote raid stop id={ActionBus.Current} run={ActionBus.Playing.run} ease={ease}");
  previewOnly=previewFromWheel=false;activeMove=null;waitingRelease=false;
  try{ReleaseHost();}catch(Exception ex){Note(ex);}
  try{
   if(ease&&observing&&progress>0&&transition.Value>0&&dancer&&danceCamera){
    observing=false;returning=true;orbit.Restore();
   }else FinishView();
  }finally{
   // Stop clears the run before notifying peers. Never keep an old wheel
   // selection active while the visual transition is fading out.
   if(ActionBus.Active)ActionBus.Stop();
  }
 }
 // Called before the game's input translator. Reuse its configured mouse axes.
 bool DanceCapture(List<ECommand> commands,float[] input){
  if(!observing){
   if(previewOnly&&ActionBus.Active&&WantsStop(commands))EndDance();
   return false;
  }
  if(waitingRelease&&!Input.GetKey(consumed)){
   waitingRelease=false;
   if(consumed==KeyCode.F){commands?.Remove(ECommand.EndInteracting);commands?.Remove(ECommand.BeginInteracting);}
  }
  if(!enabledSetting.Value||!ActionBus.Active){EndDance();return false;}
  if(ConfigShown||!Application.isFocused||focusGuard||focusFrame==Time.frameCount)return true;
  if(WantsStop(commands)){
   // No wheel owns this interrupt. Retire only the pending input, not the
   // catalog or cursor, and allow a new hold during camera return.
   wheelPress.Consume();
   EndDance(true);return false;
  }
  if(!FollowNative&&lookFrame!=Time.frameCount&&input!=null){
   var delta=DanceInput.Look(input);
   if(delta.sqrMagnitude>0){
    if(Input.GetMouseButton(2))orbit.Pan(delta.x,delta.y);
    else orbit.Look(delta.x,delta.y);
    lookFrame=Time.frameCount;
   }
  }
  return true;
 }
 void DanceTick(){
  // Screenshot overlays can take and return focus between two DispatchInput calls.
  // Swallow their trailing mouse release, then re-arm on a clean frame.
  if(focusGuard&&Application.isFocused&&!Input.GetMouseButton(0)&&!Input.GetMouseButton(1)){
   focusGuard=false;focusFrame=Time.frameCount;
  }
  if(previewOnly){
   var local=Local;
   if(!ActionBus.Active||(local&&!local.IsInventoryOpened&&(!previewFromWheel||HasWorldRig(local))))EndDance();
  }
  if(returning){
   if(!enabledSetting.Value||!Application.isFocused||!body||!danceCamera||dancer!=Local||!Alive(dancer)||
      Busy(dancer)||danceCamera!=CameraManager.Instance?.Camera||body.PointOfView.Value!=previousView||
      Time.timeScale<=0||Input.GetMouseButton(0)||Input.GetMouseButton(1)){FinishView();return;}
   progress=DanceOrbit.Progress(progress,false,Time.unscaledDeltaTime,transition.Value);
   if(progress<=0)FinishView();
   return;
  }
  if(!observing)return;
  progress=DanceOrbit.Progress(progress,true,Time.unscaledDeltaTime,transition.Value);
  orbit.Restore();
  if(!enabledSetting.Value||!ActionBus.Active||dancer!=Local||!Alive(dancer)||!body||!danceCamera){
   EndDance();return;
  }
  if(!Application.isFocused||focusGuard||focusFrame==Time.frameCount)return;
  if(dancer.IsInventoryOpened||danceCamera!=CameraManager.Instance?.Camera||(origin-dancer.Position).sqrMagnitude>.16f){
   EndDance();return;
  }
  if(body.PointOfView.Value!=previousView){previousView=body.PointOfView.Value;EndDance(previousView!=EPointOfView.FreeCamera);return;}
  if(!FollowNative&&!ConfigShown&&!PanelBlocks&&!pressing&&blockFrame!=Time.frameCount&&Time.frameCount!=startFrame)
   orbit.Zoom(Input.mouseScrollDelta.y);
  stowed.Refresh(dancer.HandsController?.ControllerGameObject);
  if(hostPose==null&&Time.unscaledTime-startedDance>.65f){
   foreach(var pair in layers)if(!pair.Key.Preview&&pair.Value.actor==dancer&&pair.Value.view.Supports(ActionBus.Current))return;
   Once("No local emote rig, releasing orbit");EndDance();
  }
 }
 bool FollowNative=>previousView==EPointOfView.ThirdPerson&&nativeDanceView?.Value==true;
 Coroutine orbitEnd;
 System.Collections.IEnumerator ReleaseRenderedView(){
  var wait=new WaitForEndOfFrame();
  while(observing||returning){
   yield return wait;
   orbit.Restore();
  }
  orbitEnd=null;
 }
 void StopRenderedView(){
  if(orbitEnd!=null){StopCoroutine(orbitEnd);orbitEnd=null;}
  orbit.Restore();
 }
 void StageDanceView(){
  if((!observing&&!returning)||!dancer||!danceCamera||FollowNative)return;
  if(!danceCamera.isActiveAndEnabled||danceCamera!=CameraManager.Instance?.Camera)return;
  float ratio=ViewRatio(dancer);
  if(orbitEnd==null)orbitEnd=StartCoroutine(ReleaseRenderedView());
  orbit.Stage(danceCamera,dancer.Position+Vector3.up*(.93f*ratio),occlusionMask,Time.unscaledDeltaTime,progress,ratio);
 }
 void OrbitCamera(Camera cam){
  try{
   if(!observing&&!returning){RenderLift(cam);OrdinaryView(cam);return;}
   if(cam==danceCamera)StageDanceView();
  }
  catch(Exception e){EndDance();Note(e);}
 }
 void AfterCamera(Camera cam){
  try{gear?.End(cam);}catch(System.Exception ex){GearFault(ex);}
  try{DrawContacts(cam);}catch(System.Exception e){Note(e);}
  if(cam==assemblyCamera)RestoreAssembly();
  RestoreWearables(cam);
  orbit.After(cam);pov.After(cam);if(cam==liftedCamera)RestoreLift();
  foreach(var layer in layers.Values){layer.magazine.After(cam);layer.itemOffset.After(cam);layer.leftOffset.After(cam);layer.gaze.After(cam);}
 }
}
}
