using EFT;
using EFT.InventoryLogic;
using UnityEngine;
using Gun=EFT.Player.FirearmController;

namespace com.volcano.characterbridge {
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
 // An auxiliary item and the compass have separate lifetimes from
 // ControllerGameObject. Only accept a live visual owned by this actor.
 static readonly System.Reflection.FieldInfo propTransforms=typeof(Player).GetField("_propTransforms",
  System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public);
 static Transform LeftVisual(Player actor){
  if(!actor||!Alive(actor))return null;
  if(actor.LeftHandController is EFT.ItemInHandSubsystem.LeftHandController left){
   var prop=left._leftHandItem;
   if(prop&&prop.gameObject.activeInHierarchy&&left._handBone&&prop.parent==left._handBone&&
      left._handBone==actor.PlayerBones?.LeftPalm)return prop;
  }
  if(actor.HandsController is Player.ItemHandsController hands&&hands&&!hands.Destroyed&&
     hands.CompassState?.Value==true&&propTransforms?.GetValue(actor) is Transform[] props&&props.Length>0){
   var compass=props[0];
   if(compass&&compass.gameObject.activeInHierarchy&&compass.parent&&
      compass.parent==actor.PlayerBones?.Ribcage?.Original)return compass;
  }
  return null;
 }
 static Transform HandVisual(Player.AbstractHandsController controller){
  if(!controller||controller.Destroyed)return null;
  var root=controller.ControllerGameObject;
  if(!root)return null;
  if(controller is Player.QuickUseItemController quick){
   var child=quick._usableItemGameObject;
   return child&&child.transform.IsChildOf(root.transform)?child.transform:null;
  }
  return root.transform;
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
  if(controller is Player.QuickUseItemController)return HoldMotion.QuickUse;
  if(controller is Player.UsableItemController device){
   if(device is PortableRangeFinderController&&device.IsAiming)site=TreatmentSite.Head;
   return HoldMotion.Device;
  }
  if(controller is Player.MedsController meds){
   if(controller.Item is FoodDrink)return HoldMotion.Consume;
   if(controller.Item is Meds){site=Site(meds);return HoldMotion.Treat;}
  }
  if(controller is Gun gun){
   if(gun.Item!=null&&gun.Item.IsStationaryWeapon)return HoldMotion.Released;
   // The host's reload predicate does not cover all ammunition handling.
   // Release the support hand without attaching a loose round or accessory.
   var op=gun.CurrentOperation;
   if(gun.IsInReloadOperation()||op is Gun.LauncherReload||op is Gun.LoadAmmoToUnderbarrelWeapon||
      op is Gun.DischargeAmmoFromUnderbarrelWeapon||op is Gun.DischargeOperation)return HoldMotion.Reload;
   if(op is Gun.UtilityOperation||op is Gun.LauncherUtilityOperation||
      op is Gun.ExamineMalfunctionTypeOperation||op is Gun.RepairMalfunction||op is Gun.RechamberOperation||
      op is Gun.RollCylinderOperation||op is Gun.ToggleLauncherOperation||op is Gun.ToggleBipodOperation||
      op is Gun.FoldStockOperation||op is Gun.AddModOperation||op is Gun.RemoveModOperation||
      op is Gun.DropBackpackOperation)return HoldMotion.Inspect;
   if(Reaching(actor)||actor.LeftHandController?.InAction==true||gun.CompassState?.Value==true||gun.FirearmsAnimator?.Animator!=null&&gun.IsInInteraction())
    return HoldMotion.Interact;
   return HoldMotion.Firearm;
  }
  return HoldMotion.Shared;
 }
 static bool SameController(Layer layer,Player.AbstractHandsController current){
  if(!current||current!=layer.heldController||current.Destroyed)return false;
  return !(current is Player.BaseGrenadeHandsController grenade)||InHand(grenade);
 }
}
}
