using Pack=CharacterBridge.WorkshopRuntime.CharacterModel;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using EFT;
using EFT.UI;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class DancePlugin {
 ConfigEntry<bool> compatibleDances;
 readonly Pack hostActions=new Pack{p=HostDance.Catalog()};
 HostDance hostPose;
 readonly VisualTarget hostLens=new VisualTarget();
 readonly HeldVisuals hostPreviewItem=new HeldVisuals();
 static Transform FindPreviewItem(Transform anchor,MenuPlayerPoser poser){
  if(!anchor)return null;
  var chest=poser?poser.PBones?.Ribcage?.Original:null;
  if(!chest||!chest.IsChildOf(anchor))chest=anchor.Find("Base HumanSpine1/Base HumanSpine2/Base HumanSpine3/Base HumanRibcage");
  if(chest)for(int i=0;i<chest.childCount;i++){
   var child=chest.GetChild(i);
   if(child.gameObject.activeInHierarchy&&child.GetComponent<WeaponPrefab>())return child;
  }
  return null;
 }
 void SyncHostItem(){
  if(!hostPreview||hostPose==null)return;
  var root=hostPose.Anchor;
  var poser=poseView?poseView.ModelPlayerPoser:root?root.GetComponentInParent<MenuPlayerPoser>():null;
  var item=FindPreviewItem(root,poser);
  hostPreviewItem.Refresh(item?item.gameObject:null);
 }
 PlayerBody wheelBody,poseBody;
 bool wheelIsHostPreview;
 PlayerModelView latestPreview;
 PlayerModelView wheelView,poseView;
 bool hostPreview,hostChanged;
 void UpdateHostLibrary(List<KeyValuePair<string,Library>> books){
  Catalog(hostActions).moves=HostDance.Moves(hostActions.p,books);
  Log.LogInfo("Host emote catalog count="+Catalog(hostActions).moves.Length);
 }
 static bool Live(PlayerBody b)=>b&&b.gameObject.activeInHierarchy&&b.BodySkins!=null&&b.BodySkins.Count>0;
 static bool LiveView(PlayerModelView v)=>v&&v.gameObject.activeInHierarchy&&Live(v.PlayerBody);
 bool Managed(PlayerBody b){
  foreach(var pair in core.targets)
   if(pair.wearBody==b||pair.rig.Anchor&&pair.rig.Anchor.IsChildOf(b.transform))return true;
  return false;
 }
 Pack HostPack(bool preview){
  if(!compatibleDances.Value||Catalog(hostActions).moves.Length==0)return null;
  if(!preview&&LiveView(latestPreview)&&(!Alive(Local)||!Live(Local.PlayerBody)))preview=true;
  wheelView=null;wheelBody=null;
  if(preview){
   // Only search active preview owners on key-down. Never guess from a global skin list.
   var view=LiveView(latestPreview)?latestPreview:null;
   if(!view){
    var active=Object.FindObjectsByType(Il2CppType.Of<PlayerModelView>(),FindObjectsInactive.Exclude,FindObjectsSortMode.None)
      .Select(item=>item.TryCast<PlayerModelView>()).Where(LiveView).Take(2).ToArray();
    if(active.Length==1)view=active[0];
   }
   if(view){wheelBody=view.PlayerBody;wheelView=view;}
   else{
    var local=Local;
    var bodies=Object.FindObjectsByType(Il2CppType.Of<PlayerBody>(),FindObjectsInactive.Exclude,FindObjectsSortMode.None)
      .Select(item=>item.TryCast<PlayerBody>())
     .Where(b=>Live(b)&&(!local||local.PlayerBody!=b)&&Rig.IsPreview(b.transform)).Take(2).ToArray();
    if(bodies.Length==1)wheelBody=bodies[0];
   }
  }else if(Local)wheelBody=Local.PlayerBody;
  if(!Live(wheelBody)||Managed(wheelBody))return null;
  wheelIsHostPreview=preview;
  return hostActions;
 }
 void ReleaseHost(){
  hostLens.Reset();
  var prior=hostPose;hostPose=null;poseBody=null;poseView=null;hostPreview=false;
  try{hostPreviewItem.Restore();}finally{prior?.Dispose();}
 }
 bool StartHost(Emote move,bool preview){
  ReleaseHost();
  var b=wheelBody;
  if(!compatibleDances.Value||!Live(b)||Managed(b))return false;
  if(preview){
   if(!ReferenceEquals(wheelView,null)&&(!LiveView(wheelView)||wheelView.PlayerBody!=b))return false;
   if(Local&&b==Local.PlayerBody)return false;
  }else if(!Local||Local.PlayerBody!=b)return false;
  var skins=new HashSet<SkinnedMeshRenderer>();
  var excluded=new HashSet<SkinnedMeshRenderer>();
  foreach(var part in b.BodySkins)if(part.Value)
   foreach(var r in part.Value.GetRenderers())if(r?.TryCast<SkinnedMeshRenderer>() is { } s)
    (part.Key==EBodyModelPart.Hands?excluded:skins).Add(s);
  foreach(var s in b.GetComponentsInChildren<SkinnedMeshRenderer>(false))skins.Add(s);
  if(b.SlotViews!=null)for(int i=0;i<b.SlotViews.Count;i++){
   var slot=b.SlotViews.GetByIndex(i);
   if(slot?.Renderers!=null)foreach(var r in slot.Renderers)if(r?.TryCast<SkinnedMeshRenderer>() is { } s)skins.Add(s);
  }
  skins.ExceptWith(excluded);
  foreach(var layer in core.targets){var rig=layer.rig;skins.Remove(rig.Skin);skins.ExceptWith(rig.Drivers);}
  hostPose=HostDance.Attach(skins,move.data);
  if(hostPose==null){
   Log.LogWarning($"Host emote skipped, no compatible visible skeleton. skins={skins.Count} preview={preview}");
   return false;
  }
  hostChanged=false;hostPreview=preview;poseBody=b;poseView=wheelView;
  SyncHostItem();
  Log.LogInfo($"Host emote start id={move.id} mapped={hostPose.Mapped} preview={preview}");
  return true;
 }
 // Reuse the menu's actual turntable. Some menu replacements instantiate
 // MenuPlayer without a PlayerModelView. Its skeleton root still follows it.
 static Transform PreviewRotationRoot(Transform pelvis,MenuPlayerPoser poser,PlayerModelView view){
  if(!poser&&view)poser=view.ModelPlayerPoser;
  return poser&&pelvis.IsChildOf(poser.transform)?poser.transform:pelvis.parent;
 }
 void StepHost(){
  if(hostPose==null)return;
  var state=ActionBus.Playing;
  bool valid=hostPreview?previewOnly&&(ReferenceEquals(poseView,null)||(LiveView(poseView)&&poseView.PlayerBody==poseBody)):
   observing&&dancer&&dancer.PlayerBody==poseBody;
  float? heading=state.facing;
  if(valid&&hostPreview&&facingMode.Value==CameraFacing&&hostPose.Anchor)
   heading=hostLens.Heading(state.run,null,hostPose.VisiblePart,hostPose.Anchor.position,
    PreviewRotationRoot(hostPose.Anchor,null,poseView));
  if(!valid||hostChanged||!compatibleDances.Value||!ActionBus.Active||!Live(poseBody)||Managed(poseBody)||
     !hostPose.Sample(ActionBus.Now-state.start,heading)){EndDance();return;}
  SyncHostItem();
 }
}
}
