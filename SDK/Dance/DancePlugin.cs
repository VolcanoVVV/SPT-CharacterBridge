global using BepInEx.Unity.IL2CPP.Configuration;
using BepInEx.Unity.IL2CPP;
using Pack=CharacterBridge.WorkshopRuntime.CharacterModel;
using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using EFT;
using EFT.InputSystem;
using UnityEngine;

namespace CharacterBridge {
[BepInPlugin("com.volcano.characterbridge.dance","Volcano-CharacterBridge Dance",BridgeRelease.Version)]
[BepInDependency("com.volcano.characterbridge",BridgeRelease.Version)]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed partial class DancePlugin:BasePlugin,IPerformance {
 WorkshopRuntime core;
 ConfigEntry<float> transition;
 int occlusionMask;
 static string Location=>typeof(DancePlugin).Assembly.Location;
 IReadOnlyList<Pack> packs=>core.Models;
 ConfigEntry<bool> gazeDance,gazeMenu,gazeRaid,hideCarried;
 ConfigEntry<KeyboardShortcut> danceKey;
 ConfigEntry<string> facingMode;
 ConfigEntry<bool> nativeDanceView;
 const string CameraFacing="摄像机朝向",ModelFacing="模型朝向";
 bool PanelBlocks=>core.PanelBlocks;
 bool ConfigShown=>core.ConfigShown;
 static Player Local=>Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
 static bool Alive(Player p)=>p&&p.HealthController?.IsAlive==true;
 static bool Busy(Player p)=>BusyReason(p)!=null;
 static string BusyReason(Player p){
  if(p.IsInventoryOpened)return "inventory";
  if(p.HandsController?.IsAiming==true)return "aim";
  if(p.IsSprintEnabled)return "sprint";
  if(p.MovementContext!=null&&p.MovementContext.PlayerAnimatorGetIsVaulting())return "vault";
  return null;
 }
 void Once(string message){if(notices.Add(message))Log.LogInfo(message);}
 void Note(Exception ex)=>core.Note(ex);
 // Retain the old configuration keys. Only the add-on binds these entries.
 ConfigEntry<T> General<T>(string section,string key,T initial,string help)=>core.General(section,key,initial,help);
 ConfigEntry<T> General<T>(string section,string key,T initial,ConfigDescription desc)=>core.General(section,key,initial,desc);
 public override void Load(){
  var host=BridgePlugin.Workshop??throw new InvalidOperationException("CharacterBridge core unavailable");
  if(host.stage!=null)throw new InvalidOperationException("Duplicate performance provider");
  occlusionMask=LayerMask.GetMask("HighPolyCollider","LowPolyCollider","Terrain","Default");
  actionFiles=new RoleDiscovery(message=>Log.LogInfo("Dance "+message),Library.IsKey);
  host.RegisterPerformance(this,BindControls);
  // Keep native scene visibility updating as the camera orbits.
  EnableCulling();
  Log.LogInfo("Dance add-on ready");
 }
 internal void BindControls(WorkshopRuntime host){
  core=host;
  transition=General("动作镜头","视角过渡时长（秒）",.42f,new ConfigDescription("第一和第三人称之间的视角过渡。0 为立即切换。",new AcceptableValueRange<float>(0,1.2f)));
  SetupParty();SetupActionPreview();
  compatibleDances=General("动作","原版与兼容骨架",true,"允许本地玩家与角色预览使用动作库。支持标准人体骨架和兼容的独立蒙皮，停止时恢复原绑定。");
  danceKey=General("动作","切换舞步",new KeyboardShortcut(KeyCode.N),"长按打开动作转盘，滚轮换页，R 编辑，再选当前动作停止。");
  hideCarried=General("装备适配","跳舞时隐藏枪械装备",false,"仅在身体动作播放及淡出时隐藏两个背负槽和腰侧收纳槽。关闭时随展示骨架移动，保留背包、护甲和动作自带道具。");
  nativeDanceView=General("动作镜头","第三人称舞蹈沿用游戏镜头",false,"仅从第三人称开舞时生效。启用后继续播放动作，暂停自动环绕、缩放和拖动，方便对照游戏原有机位。");
  facingMode=General("动作镜头","跳舞朝向",CameraFacing,new ConfigDescription("菜单和仓库朝向绘制本角色的预览镜头，战局沿用开舞时的视角。菜单中仍可拖动预览角色旋转。战局中开舞后锁定，环绕镜头不带动身体。",new AcceptableValueList<string>(CameraFacing,ModelFacing)));
  gazeMenu=General("动作视线","主界面舞蹈注视",true,"主界面及角色预览播放动作时看向镜头，受跳舞总开关控制。");
  gazeRaid=General("动作视线","战局舞蹈注视",true,"战局中播放动作时看向主相机，不改变角色移动方向。");
  gazeDance=General("动作视线","跳舞时看向摄像机",true,"主界面和战局跳舞时注视镜头的总开关。");
 }
 public override bool Unload(){
  DisableCulling();
  if(core==null||!ReferenceEquals(core.stage,this))return true;
  core.stage=null;
  try{Suspend();}
  finally{
   ReleasePendingBook();
   foreach(var book in books.Values)if(book.bundle)book.bundle.Unload(false);
   books.Clear();catalogs.Clear();
  }
  return true;
 }
 void IPerformance.Suspend()=>Suspend();
 void Suspend(){
  actionFiles?.Suspend();
  StopRenderedView();ReleaseWheel(true);EndDance();ClearParty();
  wheelPress=default;blockedClick=false;lastView=null;
  DisposeActionPreview();DisposeBackground();SaveLayout();painter?.Dispose();painter=null;
  ActionBus.Step(false);ActionBus.Reset();
 }
 bool IPerformance.Active=>ActionBus.Active;
 bool IPerformance.Sampling=>ActionBus.Active||ActionBus.HasPeers;
 bool IPerformance.Observing=>observing||returning;
 bool IPerformance.OwnsCursor=>ownsCursor;
 bool IPerformance.HideCarried=>hideCarried.Value;
 bool IPerformance.Gaze(bool preview)=>gazeDance.Value&&(preview?gazeMenu.Value:gazeRaid.Value);
 bool IPerformance.Showing(Player actor)=>(observing||returning)&&actor&&actor==dancer;
 bool IPerformance.Capture(List<ECommand> commands,float[] axes){
  try{return Block()||DanceCapture(commands,axes);}
  catch(Exception e){
   try{ReleaseWheel(true);EndDance();}catch(Exception cleanup){Note(cleanup);}
   Once("Dance input unavailable: "+e.Message);
   return false;
  }
 }
 void IPerformance.CancelInput(){ReleaseWheel(true);blockedClick=false;}
 void IPerformance.Focus(bool focused){
  focusGuard=true;
  if(!focused){ReleaseWheel(true);blockedClick=false;}
 }
 void IPerformance.Draw(){
  if(painter==null||wheel==null)return;
  if(backdropFrame!=Time.frameCount)painter.Backdrop=null;
  painter.Draw(wheel,Time.unscaledTime,ActionBus.Current,keyLabel);
  if(wheel.open&&Event.current.isMouse)Event.current.Use();
 }
 bool disabled;
 void IPerformance.Tick(){
  if(!core.Enabled){
   try{
    ActionBus.Step(false);WheelTick();
    if(!disabled){EndDance();ClearParty();disabled=true;}
   }catch(Exception e){Note(e);}
   return;
  }
  disabled=false;
  try{ScanActions();}catch(Exception e){Note(e);}
  try{ActionBus.Step(true);WheelTick();DanceTick();StepHost();}catch(Exception error){ReleaseWheel(true);EndDance();Note(error);}
 }
 void IPerformance.Late(){
  try{PartyTick();}catch(Exception error){ClearParty();Note(error);}
  try{StageDanceView();}catch(Exception error){EndDance();Note(error);}
 }
 void IPerformance.Preview(EFT.UI.PlayerModelView view)=>latestPreview=view;
 void IPerformance.Invalidate(PlayerBody body){if(!body||poseBody==body)hostChanged=true;}
 void IPerformance.Observe(Camera cam,EFT.UI.PlayerModelView parent,int rank){
  if(hostPreview&&hostPose!=null&&hostPose.Anchor&&(!parent||!poseView||parent==poseView))
   hostLens.Observe(cam,hostPose.VisiblePart,hostPose.Anchor.position+Vector3.up*.55f,hostPose.Anchor.position,parent?4:rank);
 }
 void IPerformance.RememberView(Camera cam)=>RememberView(cam);
 void IPerformance.OrbitCamera(Camera cam)=>OrbitCamera(cam);
 void IPerformance.Background(Camera cam,RenderTexture resolved)=>Background(cam,resolved);
 void IPerformance.AfterCamera(Camera cam)=>orbit.After(cam);
 void IPerformance.RestoreOrbit()=>RestoreFrame();
 float Facing(Player actor,float cameraHeading){
  if(facingMode.Value==CameraFacing)return cameraHeading;
  foreach(var pair in core.targets)
   if(!pair.rig.Preview&&pair.actor==actor&&pair.rig.BodyHeading.HasValue)
    return pair.rig.BodyHeading.Value;
  return Mathf.Repeat(actor.Rotation.x,360);
 }
 PoseSample IPerformance.Sample(WorkshopRuntime.RolePose layer,float yaw){
  var r=layer.rig;
  var state=ActionBus.Read(layer.actor,r.Preview);
  var move=Match(layer.source,state.id,state.key);
  int id=move!=null?state.id:0;
  float elapsed=id>0?(float)(ActionBus.Now-state.start):0;
  float? heading=r.Preview?r.BodyHeading:state.facing??yaw;
  if(r.Preview&&id>0&&elapsed>=0&&facingMode.Value==CameraFacing)
   heading=layer.target.Heading(state.run,r.BodyHeading,r.Skin,r.RootTarget,
    PreviewRotationRoot(r.Anchor,layer.poser,layer.ownerView));
  return new PoseSample{run=state.run,id=id,elapsed=elapsed,heading=heading,bones=move?.data.bone.Length??0};
 }
}
}
