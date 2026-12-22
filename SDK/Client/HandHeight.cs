using System.Collections.Generic;
using BepInEx.Configuration;
using EFT;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public sealed partial class Plugin {
 ConfigEntry<float> handHeight,gunScale,armScale;
 readonly Dictionary<SkinnedMeshRenderer,(ArmSkin fit,Pack pack)> armSkins=new Dictionary<SkinnedMeshRenderer,(ArmSkin,Pack)>();
 readonly List<SkinnedMeshRenderer> staleArms=new List<SkinnedMeshRenderer>();
 void TrackArms(Pack pack,SkinnedMeshRenderer skin){
  if(armSkins.TryGetValue(skin,out var entry)){
   if(entry.fit.Valid&&entry.pack==pack)return;
   entry.fit.Dispose();armSkins.Remove(skin);
  }
  if(!skin.rootBone)return;
  var bones=skin.bones;
  if(bones.Length==0||bones.Length!=skin.sharedMesh.bindposes.Length||System.Array.Exists(bones,b=>!b))return;
  var avatar=pack.model.GetComponentInChildren<SkinnedMeshRenderer>(true);
  var pose=FirstPersonHands.TryCreate(skin,avatar,pack.p,pack.bindings.hands)
   ??RoleModule.Find(pack.p.id)?.CreateFirstPerson(pack.p,avatar,skin);
  string route=pose==null?"host":skin.sharedMesh.GetBlendShapeIndex("PMX_Rest")>=0?"rest":"module";
  if(pose==null){
   pose=FirstPersonHands.Recover(skin,avatar,pack.p,pack.bindings.hands);
   if(pose!=null)route="recovered";
  }
  float size=pose==null?ArmSize.Measure(pack.p,avatar,skin):1;
  var fit=pose!=null?new ArmSkin(skin,pose):new ArmSkin(skin,size,pack.bindings.hands);
  fit.ContactQuality=SelectedContacts;
  armSkins.Add(skin,(fit,pack));
  fit.Set(skin.enabled?armScale.Value:0);
  Once($"First person {pack.p.id} custom={fit.Custom} span={size:F3} strength={armScale.Value:F2} scale={fit.Scale:F3} route={route}");
 }
 // Resample after a late host animation pass, including on the first visible frame.
 void SampleArms(Camera camera){
  foreach(var pair in armSkins){
   var fit=pair.Value.fit;
   if(!fit.Custom||!fit.Valid||(camera.cullingMask&(1<<pair.Key.gameObject.layer))==0||!pair.Key.enabled||!pair.Key.gameObject.activeInHierarchy)continue;
   try{fit.Set(armScale.Value);}catch(System.Exception e){Note(e);}
  }
 }
 void UpdateArms(){
  staleArms.Clear();
  foreach(var pair in armSkins){
   var skin=pair.Key;var fit=pair.Value.fit;
   if(!fit.Valid){fit.Dispose();staleArms.Add(skin);continue;}
   try{
    fit.ContactQuality=SelectedContacts;
    if(!skin.enabled||!skin.gameObject.activeInHierarchy)continue;
    float previous=fit.Scale;
    if(fit.Set(armScale.Value))
     Track(pair.Value.pack,skin,true);
    if(fit.Custom&&previous!=fit.Scale&&skin.enabled&&skin.gameObject.activeInHierarchy)
     Once($"First person {pair.Value.pack.p.id} strength={armScale.Value:F2} scale={fit.Scale:F3}");
   }catch(System.Exception e){fit.Dispose();staleArms.Add(skin);Note(e);}
  }
  foreach(var skin in staleArms)armSkins.Remove(skin);
 }
 void RestoreArms(){
  foreach(var pair in armSkins)pair.Value.fit.Dispose();
  armSkins.Clear();staleArms.Clear();
 }
 static bool ExternalView(Rig rig,Layer layer){
  if(rig.Preview)return true;
  var actor=layer.actor;
  return actor&&(!actor.IsYourPlayer||actor.PlayerBody&&actor.PlayerBody.PointOfView.Value==EPointOfView.ThirdPerson);
 }
 readonly PreviewWeapons previewWeapons=new PreviewWeapons();
 static void PreviewWeaponCreated(EFT.UI.PlayerModelLoader __instance,EFT.InventoryLogic.Item __2){
  var self=owner;
  if(!self||__instance==null)return;
  try{
   var weapon=__instance._weaponPrefab;
   if(!weapon)return;
   self.previewWeapons.Record(weapon.transform,PreviewKey(__2));
  }catch(System.Exception ex){self.Note(ex);}
 }
 static Transform PreviewItem(Rig rig,Layer layer){
  if(layer.previewItem&&layer.previewItem.gameObject.activeInHierarchy&&layer.previewItem.IsChildOf(rig.Anchor)&&
     (!layer.poser||layer.poser.PBones?.Ribcage?.Original==layer.previewItem.parent))
   return layer.previewItem;
  if(!ReferenceEquals(layer.previewItem,null)){layer.previewItem=null;layer.nextItemCheck=0;}
  if(Time.unscaledTime<layer.nextItemCheck)return null;
  layer.nextItemCheck=Time.unscaledTime+.25f;
  var poser=rig.Anchor.GetComponentInParent<MenuPlayerPoser>();
  if(!poser){
   var menu=rig.Anchor.GetComponentInParent<EFT.UI.PlayerModelView>();
   if(menu is not null)poser=menu.ModelPlayerPoser;
  }
  layer.poser=poser;
  return layer.previewItem=FindPreviewItem(rig.Anchor,poser);
 }
 internal static Transform FindPreviewItem(Transform anchor,MenuPlayerPoser poser){
  if(!anchor)return null;
  var chest=poser?poser.PBones?.Ribcage?.Original:null;
  if(!chest){
   var bones=anchor.GetComponentInParent<PlayerBones>();
   chest=bones?bones.Ribcage?.Original:null;
  }
  if(!chest||!chest.IsChildOf(anchor))
   chest=anchor.Find("Base HumanSpine1/Base HumanSpine2/Base HumanSpine3/Base HumanRibcage");
  if(!chest)return null;
  for(int i=0;i<chest.childCount;i++){
   var child=chest.GetChild(i);
   if(child.gameObject.activeInHierarchy&&child.TryGetComponent<WeaponPrefab>(out _))
    return child;
  }
  return null;
 }
 static int PreviewWeaponType(Layer layer){
  var animator=layer.poser?layer.poser.PlayerAnimatorController:null;
  return animator&&animator.isInitialized?animator.GetInteger(PlayerAnimator.WEAPON_TYPE):-1;
 }
 void UpdateBodyPose(Rig rig){
  rig.WalkWeight=0;
  if(!layers.TryGetValue(rig,out var layer)){rig.UpdatePose(0);return;}
  layer.scaledItem=null;layer.heldController=null;layer.leftVisual=null;
  if(!ExternalView(rig,layer)){layer.walk=default;rig.UpdatePose(0);return;}
  var actor=layer.actor;
  if(!rig.Preview&&actor&&Alive(actor)&&rig.P.ik>0&&!layer.view.BodyAction&&actor.MovementContext!=null)
   rig.WalkWeight=layer.walk.Advance(actor.Position,Time.deltaTime,actor.IsSprintEnabled,actor.MovementContext.IsGrounded);
  else layer.walk=default;
  // Resolve the visual even when item scaling is disabled or the span is standard.
  if(layer.view.ActionId==0&&!layer.view.BodyAction&&(handHeight.Value>0||gunScale.Value>0||layer.pack.bindings.hands["palm"]>0)){
   if(!rig.Preview)layer.leftVisual=LeftVisual(layer.actor);
   Transform visual=null;
   if(rig.Preview)visual=PreviewItem(rig,layer);
   else if(Alive(layer.actor)&&layer.actor.HandsController is {} controller&&!(controller is Player.EmptyHandsController)){
    visual=HandVisual(controller);
    if(visual)layer.heldController=controller;
   }
   if(visual&&visual.gameObject.activeInHierarchy&&!rig.Anchor.IsChildOf(visual)){
    var site=TreatmentSite.Common;
    int type=rig.Preview?PreviewWeaponType(layer):-1;
    var motion=rig.Preview?(type==EFT.UI.PlayerModelLoader.MELEE_WEAPON?HoldMotion.Melee:
     type==EFT.UI.PlayerModelLoader.THROWABLE_WEAPON?HoldMotion.Throwable:HoldMotion.Shared):
     ResolveMotion(layer.actor,layer.heldController,out site);
    bool resize=rig.Preview?(type==0||type==1):layer.heldController is Player.FirearmController;
    float size=rig.ArmRatio<1&&resize?gunScale.Value:0;
    int tier=rig.Preview?0:cull.Value&&!rig.Skin.isVisible?2:(int)layer.detail.Tier;
    float dt=CharacterDetail.PresentationDelta(rig.Preview,rig.Preview?Time.unscaledDeltaTime:Time.deltaTime);
    float height=motion==HoldMotion.Shared&&!resize&&!rig.Preview?0:handHeight.Value;
    if(motion!=HoldMotion.Released&&motion!=HoldMotion.World)layer.scaledItem=visual;
    if(layer.leftVisual&&motion==HoldMotion.Firearm)motion=HoldMotion.Interact;
    bool reaching=!rig.Preview&&(motion==HoldMotion.Melee||motion==HoldMotion.Throwable||
     motion==HoldMotion.Device||motion==HoldMotion.QuickUse)&&(layer.leftVisual||Reaching(layer.actor));
    rig.UpdateInteraction(visual,motion,height,size,layer.pack.bindings.hands,dt,tier,SelectedContacts,site,reaching);
    if(layer.leftVisual&&!rig.CaptureOffhand(layer.leftVisual))layer.leftVisual=null;
    return;
   }
  }
  if(layer.leftVisual){
   rig.UpdatePose(handHeight.Value,0);
   if(!rig.CaptureOffhand(layer.leftVisual))layer.leftVisual=null;
   return;
  }
  bool free=rig.Preview?!PreviewItem(rig,layer):
   layer.actor&&(layer.actor.HandsController==null||layer.actor.HandsController is Player.EmptyHandsController);
  // Don't pull an empty hand back towards clothing while it reaches a door or loot.
  if(!rig.Preview&&free&&layer.view.ActionId==0&&!layer.view.BodyAction&&Alive(layer.actor)&&Reaching(layer.actor)){
   rig.UpdateInteraction(null,HoldMotion.World,0,0,layer.pack.bindings.hands,Time.deltaTime,0,SelectedContacts);
   return;
  }
  if(!layer.view.BodyAction&&fitWearables.Value&&free){
   var fit=layer.pack.bindings.equipment;
   rig.UpdateRelaxedPose(handHeight.Value,fit["arms"],fit["clearance"]*.001f+(layer.wear?.ArmRoom??0));
  }else if(!layer.view.BodyAction&&free)rig.UpdateRelaxedPose(handHeight.Value,0,0);
  else rig.UpdatePose(handHeight.Value,0);
 }
 static Transform CurrentVisual(Rig rig,Layer layer){
  if(rig.Preview)return PreviewItem(rig,layer);
  var go=layer.actor?layer.actor.HandsController?.ControllerGameObject:null;
  return go?go.transform:null;
 }
 void DrawHeldItems(Camera cam){
  foreach(var pair in layers){
   var rig=pair.Key;var layer=pair.Value;
   if(cam.cameraType==CameraType.Preview&&!rig.Preview)continue;
   if(!rig.Showing||!ExternalView(rig,layer)||
      rig.Skin.shadowCastingMode==ShadowCastingMode.ShadowsOnly||
      (cam.cullingMask&(1<<rig.Skin.gameObject.layer))==0)continue;
   // Both menu views use a preview actor. Stow independently of scaling.
   bool hide=rig.Preview&&layer.previewDance&&stage?.Active==true;
   if(!rig.Preview&&layer.leftVisual&&layer.view.ActionId==0&&!layer.view.BodyAction&&
      layer.leftVisual==LeftVisual(layer.actor)&&!cam.transform.IsChildOf(layer.leftVisual)&&
      rig.TryOffhandOffset(layer.leftVisual,out var leftShift))
    layer.leftOffset.Apply(cam,layer.leftVisual,leftShift);
   if(!hide&&!layer.scaledItem)continue;
   Transform target;
   if(rig.Preview)target=PreviewItem(rig,layer);
   else{
    if(layer.view.ActionId!=0||layer.view.BodyAction||!Alive(layer.actor))continue;
    var controller=layer.actor.HandsController;
    if(!SameController(layer,controller))continue;
    target=HandVisual(controller);
   }
   if(!target||!target.gameObject.activeInHierarchy||rig.Anchor.IsChildOf(target)||cam.transform.IsChildOf(target))continue;
   if(hide){layer.itemOffset.Hide(cam,target);continue;}
   // A pooled or replaced visual must never inherit the last item's grip.
   if(!layer.scaledItem||target!=layer.scaledItem||!rig.MatchesGrip(target))continue;
   var offset=rig.ItemOffset;
   if(offset.sqrMagnitude<1e-10f&&rig.ItemScale==1&&rig.CurrentHold!=HoldMotion.Reload)continue;
   float scale=Mathf.Lerp(1,rig.ItemScale,rig.P.ik);
   layer.itemOffset.Apply(cam,target,offset,rig.ItemPivot,scale);
   if(rig.CurrentHold==HoldMotion.Reload&&layer.heldController is Player.FirearmController gun&&MagInHand(gun))
    layer.magazine.Apply(cam,target,rig);
  }
 }
}
}
