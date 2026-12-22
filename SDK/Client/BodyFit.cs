using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Bootstrap;
using EFT;
using EFT.CameraControl;
using HarmonyLib;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class Plugin {
 const string VisualMode="纯外观",ViewMode="视角跟随",BodyMode="完整身体";
 ConfigEntry<string> bodyMode;
 bool centerReady;
 readonly Dictionary<Rig,FitState> fitsByRig=new Dictionary<Rig,FitState>();
 readonly Dictionary<BodyPartCollider,NativeSize> centers=new Dictionary<BodyPartCollider,NativeSize>();
 readonly Dictionary<SkinnedMeshRenderer,float> rebuilding=new Dictionary<SkinnedMeshRenderer,float>();
 readonly Collider[] clearance=new Collider[64];
 readonly ViewLift viewLift=new ViewLift();
 Camera liftedCamera;
 bool Multiplayer=>Chainloader.PluginInfos.ContainsKey("com.fika.core");
 bool EquippedHidden(SkinnedMeshRenderer skin){
  if(!skin||!skinOwners.TryGetValue(skin,out var body)||!body||!body.gameObject.activeInHierarchy)return false;
  var p=Local;
  if(!p||p.PlayerBody!=body)p=body.GetComponentInParent<Player>();
  return Alive(p)&&p.PlayerBody==body&&(FollowBody()||p.IsYourPlayer&&body.PointOfView.Value==EPointOfView.FirstPerson);
 }
 bool FollowBody()=>bodyMode!=null&&bodyMode.Value!=VisualMode;
 void SetupBodies(){
  roster.RetainHidden=EquippedHidden;
  bodyMode=General("身体适配","模式",VisualMode,new ConfigDescription(
    "纯外观保留原版视角和判定。视角跟随只平移画面，开镜恢复原判定视点。完整身体将原版骨架、受击盒、插板和镜头按身高等比缩放。联机要求房主和全员兼容。",
    new AcceptableValueList<string>(VisualMode,ViewMode,BodyMode)));
  bodyMode.SettingChanged+=(_,__)=>next=0;
 }
 sealed partial class RoleBindings {
  ConfigEntry<float> bodySize;
  float pendingSize,currentSize;
  float changedAt;
  public float Size{
   get{
    var v=BodySize.Normalize(bodySize.Value);
    if(v!=pendingSize){pendingSize=v;changedAt=Time.unscaledTime;}
    if(Time.unscaledTime-changedAt>=.22f)currentSize=pendingSize;
    return currentSize;
   }
  }
  void BindSize(ConfigFile cfg,string id,string title){
   var attr=new ConfigurationManagerAttributes{Category=title,DispName="身体适配●尺寸倍率",Order=125,ShowRangeAsPercent=false};
   bodySize=cfg.Bind("Body."+id,"Size",1f,new ConfigDescription(
    "仅此角色。1 保持原模，0.65 到 1.35。停止拖动后更新。完整身体模式同步原版判定，联机以房主为准。",
    new AcceptableValueRange<float>(BodySize.Min,BodySize.Max),attr));
   currentSize=pendingSize=BodySize.Normalize(bodySize.Value);
  }
 }
 void HookBodies(){
  centerReady=false;
  try{
   hooks.Patch(AccessTools.PropertyGetter(typeof(BodyPartCollider),"RealCenter"),
               postfix:new HarmonyMethod(typeof(Plugin),nameof(ScaledCenter)));
   var cleanup=new HarmonyMethod(typeof(Plugin),nameof(BeforeBodyRelease));
   hooks.Patch(AccessTools.DeclaredMethod(typeof(Player),"OnDead",new[]{typeof(EDamageType)}),prefix:cleanup);
   hooks.Patch(AccessTools.DeclaredMethod(typeof(Player),"Dispose",Type.EmptyTypes),prefix:cleanup);
   centerReady=true;
  }catch(Exception ex){Note(ex);}
 }
 static void BeforeBodyRelease(Player __instance){
  if(!owner)return;
  try{
   foreach(var pair in owner.fitsByRig){
    if(pair.Value.actor!=__instance)continue;
    owner.ResetBody(pair.Value,pair.Key);
    BodyLink.Forget(__instance);
   }
  }catch(Exception ex){owner.Note(ex);}
 }
 static void ScaledCenter(BodyPartCollider __instance,ref Vector3 __result){
  if(owner&&owner.centers.TryGetValue(__instance,out var fit)&&fit.Ratio!=1&&__instance.Collider)
   __result=BodySize.Center(__instance.Collider.transform,__result,fit.Ratio);
 }
 sealed class FitState {
  public Player actor;
  public NativeSize native;
  public readonly List<BodyPartCollider> mapped=new List<BodyPartCollider>();
  public string status,profile;
  public uint signature;
  public float view=1;
  public float nextCheck;
  public bool blocked,resizing,failed;
  public int pose;
  public bool aiming,reported;
  public float nextReport;
 }
 static void InvalidateAim(Player p){
  if(!p||p.MainParts==null)return;
  foreach(var part in p.MainParts.Values)if(part!=null)part._posCachedForFrame=-1;
 }
 void ResetBody(FitState s,Rig r){
  bool applied=s.native!=null&&s.native.Ratio!=1;
  foreach(var key in s.mapped)centers.Remove(key);
  s.mapped.Clear();
  s.native?.Dispose();s.native=null;
  s.view=1;r.SetHostRatio(1);if(applied)InvalidateAim(s.actor);
 }
 void RemoveBody(Rig r){
  if(!fitsByRig.TryGetValue(r,out var s))return;
  fitsByRig.Remove(r);if(!s.resizing)BodyLink.Forget(s.actor);else BodyLink.Rebinding(s.actor);ResetBody(s,r);
 }
 void StopBodies(){
  RestoreLift();
  foreach(var pair in fitsByRig)ResetBody(pair.Value,pair.Key);
  fitsByRig.Clear();centers.Clear();rebuilding.Clear();BodyLink.Clear();
 }
 void BodyStatus(FitState s,Rig r,string status){
  if(status==s.status)return;
  s.status=status;
  Logger.LogInfo($"BodyFit role={r.P.id} size={r.Size:F3} height={r.BodyRatio:F4} native={r.HostRatio:F4} local={s.actor&&s.actor.IsYourPlayer} zones={s.mapped.Count} state={status}");
 }
 float InitialSize(Pack pack,SkinnedMeshRenderer part){
  if(rebuilding.TryGetValue(part,out float desired)){rebuilding.Remove(part);return desired;}
  return pack.bindings.Size;
 }
 // The original movement controller handles crouch, prone and step sizes in
 // local space. Verify its world capsule once the root has actually changed.
 static bool MotorAligned(Player p,float k){
  var cc=p.CharacterController;
  if(cc==null)return false;
  if(!cc.isEnabled)return true;
  var box=cc.bounds;
  return box.size.y<.001f||Mathf.Abs(box.size.y-Mathf.Max(cc.height,2*cc.radius)*k)<.045f;
 }
 bool Room(Player actor,NativeSize fit,float k){
  var cc=actor.CharacterController;
  if(cc==null)return false;
  if(k<=fit.Ratio+.0001f||!cc.isEnabled)return true;
  var bounds=cc.bounds;
  if(bounds.size.y<.001f)return true;
  var foot=fit.Root.position;
  var center=foot+(bounds.center-foot)*(k/fit.Ratio);
  float radius=Mathf.Max(.035f,cc.radius*k-.015f);
  var along=Vector3.up*Mathf.Max(0,(cc.height*.5f-cc.radius)*k);
  int count=Physics.OverlapCapsuleNonAlloc(center-along+Vector3.up*.025f,center+along,radius,clearance,occlusionMask,QueryTriggerInteraction.Ignore);
  if(count==clearance.Length)return false;
  for(int j=0;j<count;j++){
   var col=clearance[j];
   if(col&&!fit.Includes(col.transform)&&col.bounds.max.y>bounds.min.y+.06f)return false;
  }
  return true;
 }
 // Never enable partial coverage. Verify all native body and plate colliders,
 // including inactive plates that become active after changing equipment.
 string InspectBody(Rig r,FitState s,bool scan){
  var p=s.actor;var bones=p.PlayerBones;
  if(s.failed)return "controller-rejected";
  if(!centerReady||!BodySize.Supported(r.BodyRatio))return "unsupported";
  if(bones==null||bones.BodyTransform==null||!bones.BodyTransform.Original||bones.Head==null||!bones.Head.Original)return "no-skeleton";
  if(bones.BodyTransform.UseImitation||bones.Head.UseImitation||p.Spirit!=null&&p.Spirit.IsActive)return "imitation";
  var root=bones.BodyTransform.Original;
  var fit=s.native??(s.native=new NativeSize(root));
  if(root!=fit.Root||!fit.CanApply(r.BodyRatio)||!fit.Includes(r.Anchor)||!fit.Includes(bones.Head.Original))return "foreign-root";
  if(bones.HeadCameraCollider&&!fit.Includes(bones.HeadCameraCollider.transform))return "split-head";
  if(p.IsYourPlayer){
   if(!fit.Includes(p.CameraPosition)||!p.CameraContainer||!fit.Includes(p.CameraContainer.transform))return "split-camera";
   var spring=p.ProceduralWeaponAnimation?.HandsContainer;
   if(spring!=null&&spring.WeaponRoot&&!fit.Includes(spring.WeaponRoot))return "split-weapon";
  }
  var parts=bones.BodyPartColliders;var plates=bones.ArmorPlateColliders;
  if(parts==null||parts.Length==0||plates==null||plates.Length==0)return "missing-zones";
  int flags=0,index=0;
  bool Member(BodyPartCollider part){
   if(!part||!part.Collider||!fit.Includes(part.Collider.transform)||!fit.Includes(part.transform))return false;
   if(s.mapped.Count>0&&(index>=s.mapped.Count||s.mapped[index]!=part))return false;
   index++;return true;
  }
  foreach(var part in parts){
   if(!Member(part))return "split-zone";
   flags|=1<<(int)part.BodyPartType;
  }
  if((flags&127)!=127)return "incomplete-body";
  foreach(var plate in plates)if(!Member(plate))return "split-plate";
  if(s.mapped.Count!=0&&index!=s.mapped.Count)return "zone-change";
  if(!MotorAligned(p,fit.Ratio))return "movement-bounds";
  if(scan||Time.unscaledTime>=s.nextCheck){
   s.nextCheck=Time.unscaledTime+.35f;
   s.blocked=!Room(p,fit,r.BodyRatio);
  }
  return s.blocked?"clearance":null;
 }
 void ApplyBody(Rig r,FitState s){
  var fit=s.native;
  if(s.mapped.Count==0){
   var bones=s.actor.PlayerBones;
   s.mapped.AddRange(bones.BodyPartColliders);
   s.mapped.AddRange(bones.ArmorPlateColliders);
   foreach(var part in s.mapped)centers[part]=fit;
  }
  bool changed=!Mathf.Approximately(fit.Ratio,r.BodyRatio);
  if(!fit.Apply(r.BodyRatio)||!MotorAligned(s.actor,fit.Ratio)){
   s.failed=true;ResetBody(s,r);BodyLink.Forget(s.actor);BodyStatus(s,r,"controller-rejected");return;
  }
  if(changed)InvalidateAim(s.actor);
  r.SetHostRatio(fit.Ratio);s.view=fit.Ratio;
  BodyStatus(s,r,"full");
  if(s.actor.IsYourPlayer)ReportBody(s);
 }
 void ReportBody(FitState s){
  var p=s.actor;
  if(Time.unscaledTime<s.nextReport||p.MovementContext==null)return;
  s.nextReport=Time.unscaledTime+.3f;
  bool aim=p.HandsController?.IsAiming==true;
  int pose=p.MovementContext.IsInPronePose?-1:p.MovementContext.PoseToInt;
  if(s.pose==pose&&s.aiming==aim&&s.reported)return;
  s.pose=pose;s.aiming=aim;s.reported=true;
  float above(Vector3 point)=>point.y-p.Position.y;
  var spring=p.ProceduralWeaponAnimation?.HandsContainer;
  var muzzle=spring?.Fireport;
  Logger.LogInfo($"BodyFit sample pose={pose} ADS={aim} capsule={p.CharacterController.bounds.size.y:F3} head={above(p.PlayerBones.Head.Original.position):F3} eye={above(p.CameraPosition.position):F3} muzzle={(muzzle?above(muzzle.position):-1):F3} ratio={s.native.Ratio:F4}");
 }
 // Run before the first visibility early-out (including hidden local 1P).
 bool TickBody(Rig r,bool scan){
  layers.TryGetValue(r,out var layer);
  // Older packs can omit the presentation layer. Their native driver is
  // sufficient for stature; a failed presentation still stays fail-closed.
  var pack=layer?.pack??packs.Find(x=>x.p==r.P);
  if(pack==null){RemoveBody(r);return true;}
  float desired=pack.bindings.Size;
  var actor=layer!=null?layer.actor:!r.Preview&&r.P.outfit==null?FindActor(r):null;
  if(r.Preview||!actor||!Alive(actor)||!actor.gameObject.activeInHierarchy){
   RemoveBody(r);
   return Mathf.Approximately(r.Size,desired);
  }
  if(fitsByRig.TryGetValue(r,out var s)&&(s.actor!=actor||s.profile!=actor.ProfileId)){
   RemoveBody(r);s=null;
  }
  if(s==null){
   s=new FitState{actor=actor,profile=actor.ProfileId};
   s.signature=BodyLink.Signature(s.profile??"",r.P.id,pack.bundleCrc,r.Stature);
   fitsByRig.Add(r,s);
  }
  bool full=bodyMode.Value==BodyMode;
  bool visual=bodyMode.Value!=ViewMode&&!full;
  if(!full)s.failed=false;
  string reason=full?InspectBody(r,s,scan):visual?"visual":"view";
  bool network=Multiplayer;
  if(full&&network){
   var req=new BodyLink.Request{signature=s.signature,size=Mathf.RoundToInt(1000*r.Size),
     ready=reason==null&&!string.IsNullOrEmpty(s.profile)};
   bool approved=BodyLink.Review(actor,req,out int proposed);
   if(proposed>0)desired=BodySize.Normalize(proposed*.001f);
   if(!approved&&reason==null)reason="waiting-fika";
  }else BodyLink.Forget(actor);
  if(!Mathf.Approximately(r.Size,desired)){
   if(!network&&full&&s.native!=null&&s.mapped.Count>0&&desired>r.Size&&!Room(actor,s.native,desired*r.Stature)){
    BodyStatus(s,r,"pending-clearance");return true;
   }
   s.resizing=network&&full;rebuilding[r.Drivers[0]]=desired;return false;
  }
  if(reason==null)ApplyBody(r,s);
  else{
   if(s.native!=null&&(s.mapped.Count>0||reason!="waiting-fika"&&reason!="clearance"))ResetBody(s,r);
   s.view=!visual&&!full&&BodySize.Supported(r.BodyRatio)?r.BodyRatio:1;
   BodyStatus(s,r,reason);
  }
  return true;
 }
 internal float ViewRatio(Player p){
  if(p)foreach(var pair in fitsByRig)if(pair.Value.actor==p)return pair.Value.view;
  return 1;
 }
 void RestoreLift(){
  viewLift.Restore();liftedCamera=null;
 }
 void RenderLift(Camera camera){
  if(bodyMode.Value!=ViewMode||camera!=CameraManager.Instance?.Camera||camera.stereoEnabled)return;
  var p=Local;
  if(!Alive(p)||!p.FirstPersonPointOfView||p.HandsController?.IsAiming==true||
     p.ProceduralWeaponAnimation?.IsAiming==true||p.IsInventoryOpened||!Application.isFocused)return;
  float k=ViewRatio(p);
  if(Mathf.Approximately(k,1))return;
  var eye=camera.transform;var weapon=p.ProceduralWeaponAnimation?.HandsContainer?.WeaponRoot;
  float delta=BodySize.EyeShift(eye.position.y-p.Position.y,k);
  if(Mathf.Abs(delta)<.001f)return;
  if(Physics.SphereCast(eye.position,Mathf.Max(.04f,camera.nearClipPlane),Vector3.up*Mathf.Sign(delta),
       out var hit,Mathf.Abs(delta),occlusionMask,QueryTriggerInteraction.Ignore))
   delta=Mathf.Sign(delta)*Mathf.Max(0,hit.distance-.02f);
  RestoreLift();
  try{
   liftedCamera=camera;
   viewLift.Add(eye);
   if(weapon&&weapon!=p.Transform.Original&&!p.PlayerBones.Head.Original.IsChildOf(weapon))viewLift.Add(weapon);
   viewLift.Move(delta);
  }catch{RestoreLift();throw;}
 }
}
}
