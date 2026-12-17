using EFT;
using EFT.InventoryLogic;
using UnityEngine;
using Gun=EFT.Player.FirearmController;

namespace CharacterBridge {
public sealed partial class Plugin {
 // Read only the actor's own controller. Never resolve world pickups,
 // projectiles, loose magazines or interaction targets by scene searches.
 static bool Reaching(Player actor){
  if(actor.LeftHandInteractionTarget&&actor.ThirdIkWeight!=null&&actor.ThirdIkWeight.Value>0)return true;
  if(actor._animators==null||actor._animators.Length==0)return false;
  var body=actor.BodyAnimatorCommon;
  return body!=null&&(
   body.HasParameter(PlayerAnimator.LOOT_PARAM_HASH)&&body.GetBool(PlayerAnimator.LOOT_PARAM_HASH)||
   body.HasParameter(PlayerAnimator.INTERACT_PARAM_HASH)&&body.GetBool(PlayerAnimator.INTERACT_PARAM_HASH));
 }
 static bool InHand(Player.BaseGrenadeHandsController controller){
  var parts=controller.ThrowingParts;
  // ThrowGrenade disables the entire hand assembly when spawning a projectile.
  if(parts==null||parts.Length==0)return controller._grenadeTransform&&controller._grenadeTransform.gameObject.activeInHierarchy;
  for(int i=0;i<parts.Length;i++)if(parts[i]&&parts[i].gameObject.activeInHierarchy)return true;
  return false;
 }
 static TreatmentSite Site(Player.MedsController meds){
  // A multi-site treatment dequeues parts as each effect completes.
  var queue=meds.CurrentOperation?._bodyPartQueue;
  var current=queue!=null?(queue.Count>0?queue.Peek():EBodyPart.Common):
   meds._bodyParts.Length>0?meds._bodyParts[0]:EBodyPart.Common;
  switch(current){
   case EBodyPart.Head:return TreatmentSite.Head;
   case EBodyPart.Chest:return TreatmentSite.Chest;
   case EBodyPart.Stomach:return TreatmentSite.Stomach;
   case EBodyPart.LeftArm:return TreatmentSite.LeftArm;
   case EBodyPart.RightArm:return TreatmentSite.RightArm;
   case EBodyPart.LeftLeg:return TreatmentSite.LeftLeg;
   case EBodyPart.RightLeg:return TreatmentSite.RightLeg;
   default:return TreatmentSite.Common;
  }
 }
 static bool MagInHand(Gun gun){
  switch(gun.CurrentOperation){
   case Gun.ReloadExternalMagOperation r:
    return r._magAppeared?!r._magInsertedToWeapon:r._magPulledOutFromWeapon&&!r._magPuttedToRig;
   case Gun.InsertMagOperation insert:return insert._magAppeared&&!insert._magInserted;
   case Gun.PullOutMagOperation remove:return remove._isMagPulledOut&&!remove._isMagPutToRig;
   default:return false;
  }
 }
 static HoldMotion ResolveMotion(Player actor,Player.AbstractHandsController controller,out TreatmentSite site){
  site=TreatmentSite.Common;
  if(controller.Destroyed)return HoldMotion.Released;
  if(controller is Player.BaseGrenadeHandsController grenade)return InHand(grenade)?HoldMotion.Throwable:HoldMotion.Released;
  if(controller is Player.BaseKnifeController)return HoldMotion.Melee;
  if(controller is Player.MedsController meds){
   if(controller.Item is FoodDrink)return HoldMotion.Consume;
   if(controller.Item is Meds){site=Site(meds);return HoldMotion.Treat;}
  }
  if(controller is Gun gun){
   if(gun.Item!=null&&gun.Item.IsStationaryWeapon)return HoldMotion.Released;
   if(gun.IsInReloadOperation()||gun.CurrentOperation is Gun.LauncherReload)return HoldMotion.Reload;
   if(gun.CurrentOperation is Gun.UtilityOperation||gun.CurrentOperation is Gun.LauncherUtilityOperation)
    return HoldMotion.Inspect;
   if(Reaching(actor)||actor.LeftHandController?.InAction==true||gun.FirearmsAnimator?.Animator!=null&&gun.IsInInteraction())
    return HoldMotion.Interact;
  }
  return HoldMotion.Shared;
 }
 static bool SameController(Layer layer,Player.AbstractHandsController current){
  if(!current||current!=layer.heldController||current.Destroyed)return false;
  return !(current is Player.BaseGrenadeHandsController grenade)||InHand(grenade);
 }
}
}
