using UnityEngine;

namespace CharacterBridge {
// Motion semantics belong to the host. These values carry no game object IDs
// or references to the host's inventory, physics, or animation controllers.
public enum HoldMotion { Shared, Melee, Throwable, Consume, Treat, Reload, Inspect, Interact, World, Released, Firearm, Device, QuickUse }
public enum TreatmentSite { Common, Head, Chest, Stomach, LeftArm, RightArm, LeftLeg, RightLeg }

public sealed partial class Rig {
 readonly Link useHead,useChest,reachShoulder;
 readonly Chain leftLeg,rightLeg;
 HoldMotion hold;
 TreatmentSite site;
 Transform heldVisual;
 Vector3 transition,previousOffset;
 float remaining,assist,heightWeight;
 Vector3 armTransition,lastSupport,supportDelta;
 bool supportChanged;
 float supportTime;
 Vector3 SupportShift(){
  if(firstArm==null||!usePalm)return Vector3.zero;
  if(WorldReach)return firstArm.contact.WorldShift(contactDepth)*tuning["palm"];
  return firstArm.contact.shift;
 }
 // For a scene contact just outside elbow reach, recruit the clavicle by
 // the minimum angle allowed by the shoulder-to-target triangle. No scaling.
 void ReachShoulder(Transform upper,Vector3 goal,float radius){
  if(reachShoulder==null)return;
  Recruit(reachShoulder.dst,upper,goal,radius,14);
  // For a very short avatar the clavicle alone can run out of travel.
  // Allow a small upper-body lean only for an empty-hand scene reach.
  if(hold!=HoldMotion.World||useChest==null||!reachShoulder.dst.IsChildOf(useChest.dst)||
     (goal-upper.position).sqrMagnitude<=radius*radius)return;
  var opposite=secondArm.a.dst;
  var otherRotation=opposite.rotation;
  var head=useHead?.dst;
  var headRotation=head?head.rotation:Quaternion.identity;
  Recruit(useChest.dst,upper,goal,radius,3);
  opposite.rotation=otherRotation;
  if(head)head.rotation=headRotation;
 }
 void Recruit(Transform pivot,Transform upper,Vector3 goal,float radius,float limit){
  var lever=upper.position-pivot.position;
  var ray=goal-pivot.position;
  float a=lever.magnitude,b=ray.magnitude;
  if(a<.01f||b<.01f)return;
  float angle=Vector3.Angle(lever,ray);
  float allowed=Mathf.Acos(Mathf.Clamp((a*a+b*b-radius*radius)/(2*a*b),-1,1))*Mathf.Rad2Deg;
  float turn=Mathf.Clamp(angle-allowed,0,limit)*P.ik;
  var normal=Vector3.Cross(lever,ray);
  if(turn<.001f||normal.sqrMagnitude<1e-9f)return;
  var previous=upper.rotation;
  pivot.rotation=Quaternion.AngleAxis(turn,normal.normalized)*pivot.rotation;
  upper.rotation=previous;
 }
 bool usePalm,reachWithItem;
 float contactDepth;
 bool LeftPrimary=>hold==HoldMotion.Treat&&site==TreatmentSite.RightArm;
 bool Split=>hold==HoldMotion.Reload||hold==HoldMotion.Inspect||hold==HoldMotion.Interact;
 bool Single=>hold==HoldMotion.Device||hold==HoldMotion.QuickUse||hold==HoldMotion.Melee||hold==HoldMotion.Throwable||hold==HoldMotion.Consume||hold==HoldMotion.Treat||Split;
 bool WorldReach=>hold==HoldMotion.World||hold==HoldMotion.Interact||reachWithItem;
 Chain Primary=>LeftPrimary?firstArm:secondArm;
 public HoldMotion CurrentHold=>hold;

 // Sample each prop in its own space, independently of the host wrist.
 // A subsequent render pass may move either side of the contact.
 struct GripAnchor {
  Transform item,parent,palm;
  Vector3 localItem,localPalm;
  Quaternion localItemRotation;
  public void Capture(Transform visual,Chain arm,bool useCenter,float depth,Vector3 wristCorrection=default){
   var wrist=arm.c;
   item=visual;parent=item.parent;palm=wrist.dst;
   var native=useCenter?arm.contact.NativeGrip:wrist.src.position;
   var display=useCenter?arm.contact.DisplayGrip(depth):palm.position;
   localItem=item.InverseTransformPoint(native+wristCorrection);
   localPalm=palm.InverseTransformPoint(display);
   localItemRotation=Quaternion.Inverse(palm.rotation)*item.rotation;
  }
  public bool Matches(Transform visual)=>visual&&visual==item&&palm&&visual.parent==parent;
  public Vector3 LocalPoint=>localItem;
  public Vector3 PalmPoint=>palm.TransformPoint(localPalm);
  public Vector3 Offset(Vector3 pivot,float scale){
   var from=item.TransformPoint(localItem);
   return palm.TransformPoint(localPalm)-from-(from-pivot)*(scale-1);
  }
  public Quaternion Rotation=>palm? palm.rotation*localItemRotation : item?item.rotation:Quaternion.identity;
 }
 GripAnchor primaryGrip,offhandGrip,magazineGrip;
 // A procedural weapon can be moving independently of the arm animation.
 // Store only the displacement for this solve. Never edit EFT's bones.
 Vector3 triggerShift,supportShift;
 internal bool HasWeaponTargets {get;private set;}
 internal bool UpdateFirearm(Transform item,Transform a,Transform b,float height,float size,
                              HandValues hands,float dt,int detail,MotionContacts.Quality quality){
  bool paired=TryWeaponTargets(item,a,b);
  try{UpdateInteraction(item,HoldMotion.Firearm,height,size,hands,dt,detail,quality);}
  finally{triggerShift=supportShift=default;}
  HasWeaponTargets=paired&&Rifle;
  return HasWeaponTargets;
 }
 bool TryWeaponTargets(Transform item,Transform a,Transform b){
  if(Preview||!item||!a||!b||a==b||a==item||b==item||!a.IsChildOf(item)||!b.IsChildOf(item)||
     !a.gameObject.activeInHierarchy||!b.gameObject.activeInHierarchy||
     firstArm==null||secondArm==null||P.ik<=0)return false;
  var l=firstArm.c.src.position;var r=secondArm.c.src.position;
  var left=a.position;var right=b.position;
  // Resolve by the two live wrists, not array order or translated bone names.
  var span=right-left;
  float dot=Vector3.Dot(r-l,span);
  if(dot<0){(left,right)=(right,left);dot=-dot;}
  float expected=(r-l).magnitude,actual=span.magnitude;
  if(!(expected>.045f&&actual>.045f&&dot>.35f*expected*actual&&
       Mathf.Abs(expected-actual)<.15f&&(right-r).sqrMagnitude<.09f&&(left-l).sqrMagnitude<.09f))return false;
  triggerShift=right-r;supportShift=left-l;
  return true;
 }
 bool Anchored=>Rifle||Single;
 bool Rifle=>hold==HoldMotion.Firearm;
 bool SharedHold=>hold==HoldMotion.Shared||Rifle;
 // Bound the common translation by both arm lengths, even when the
 // height fit fades at the hip. Do not drag a firearm after a free hand.
 void FitFirearmReach(){
  if(heightWeight<=0||supportTime>0)return;
  Vector3 Error(Chain arm)=>arm.c.src.position+arm.c.src.rotation*arm.tipOffset+
   ArmTranslation(arm)+(usePalm?arm.contact.shift:Vector3.zero)-arm.a.dst.position;
  var left=Error(firstArm);
  var right=Error(secondArm);
  float l=firstArm.upper+firstArm.lower-.0001f,r=secondArm.upper+secondArm.lower-.0001f;
  if((left-right).sqrMagnitude>(l+r)*(l+r))return;
  var adjustment=Vector3.zero;
  for(int i=0;i<3;i++){
   var a=left+adjustment;
   var b=right+adjustment;
   if(a.sqrMagnitude<=l*l&&b.sqrMagnitude<=r*r)break;
   adjustment=Vector3.ClampMagnitude(a,l)-left;
   adjustment=Vector3.ClampMagnitude(right+adjustment,r)-right;
  }
  adjustment*=heightWeight;
  HandOffset+=adjustment;
  supportDelta+=adjustment;
 }
 void CaptureGrip(){
  primaryGrip.Capture(heldVisual,Primary,usePalm,contactDepth,Rifle?triggerShift:default);
  if(hold==HoldMotion.Reload)magazineGrip.Capture(heldVisual,firstArm,usePalm,contactDepth);
 }
 Vector3 HeldOffset()=>primaryGrip.Offset(ItemPivot,Mathf.Lerp(1,ItemScale,P.ik));
 public bool MatchesGrip(Transform target)=>!Anchored||primaryGrip.Matches(target);
 public Vector3 ItemOffset=>Anchored?(primaryGrip.Matches(heldVisual)?HeldOffset():Vector3.zero):HandOffset*P.ik;
 public bool HasItemRotation=>Anchored&&primaryGrip.Matches(heldVisual);
 internal Vector3 LocalGripPoint=>primaryGrip.LocalPoint;
 internal Vector3 DisplayGripPoint=>primaryGrip.PalmPoint;
 public Quaternion ItemRotation=>Anchored&&primaryGrip.Matches(heldVisual)?primaryGrip.Rotation:Quaternion.identity;

 // Only an explicitly owned, separate left-hand prop can use this channel.
 public bool CaptureOffhand(Transform visual){
  offhandGrip=default;
  if(!visual||firstArm==null||P.ik<=0||LeftPrimary||hold==HoldMotion.Reload||
     !visual.gameObject.activeInHierarchy||Anchor.IsChildOf(visual)||
     heldVisual&&(visual.IsChildOf(heldVisual)||heldVisual.IsChildOf(visual)))return false;
  offhandGrip.Capture(visual,firstArm,usePalm,contactDepth);
  return true;
 }
 public bool TryOffhandOffset(Transform visual,out Vector3 offset){
  offset=default;
  if(!offhandGrip.Matches(visual)||!visual.gameObject.activeInHierarchy)return false;
  offset=offhandGrip.Offset(Vector3.zero,1);
  return true;
 }
 // Extra translation for a magazine still parented under the scaled firearm.
 internal Vector3 SupportWrist=>firstArm.c.dst.position;
 public Vector3 MagazineOffset=>hold==HoldMotion.Reload&&magazineGrip.Matches(heldVisual)?
  magazineGrip.Offset(ItemPivot,Mathf.Lerp(1,ItemScale,P.ik))-ItemOffset:Vector3.zero;
 // Called after RenderOffset applied the parent weapon's scale and position.
 internal Vector3 RenderedMagazineOffset(Transform weapon)=>magazineGrip.Matches(weapon)?
  magazineGrip.Offset(Vector3.zero,1):Vector3.zero;

 public void UpdateInteraction(Transform visual,HoldMotion motion,float height,float size,HandValues values,
                               float dt,int detail,MotionContacts.Quality quality,TreatmentSite treatment=TreatmentSite.Common,bool reaching=false){
  if(!visual&&motion!=HoldMotion.World)motion=HoldMotion.Released;
  bool held=motion!=HoldMotion.World&&motion!=HoldMotion.Released;
  if(!held){height=size=0;visual=null;}
  if(motion==HoldMotion.Device||motion==HoldMotion.QuickUse||motion==HoldMotion.Melee||motion==HoldMotion.Throwable||motion==HoldMotion.Consume||motion==HoldMotion.Treat)
   size=0;
  bool contacts=values!=null&&values["palm"]>0&&SupportsHands&&P.ik>0&&detail<2&&quality!=MotionContacts.Quality.Legacy;
  prop=contacts?visual:null;tuning=contacts?values:null;step=dt;
  precision=quality==MotionContacts.Quality.Low?0:detail>0||quality==MotionContacts.Quality.Medium?1:2;
  try{Pose(height,size,held,motion,visual,treatment,reaching);}
  finally{prop=null;tuning=null;}
 }

 bool BeginHold(HoldMotion next,Transform visual,TreatmentSite treatment,bool reaching){
  HasWeaponTargets=false;
  if(firstArm==null||secondArm==null||P.ik<=0||secondArm.c.src!=dominantWrist)next=HoldMotion.Shared;
  primaryGrip=offhandGrip=magazineGrip=default;
  bool reset=!visual||visual!=heldVisual||step>.2f||step<0;
  bool wasSplit=Split;
  supportChanged=!reset&&next!=hold&&(wasSplit||next==HoldMotion.Interact||next==HoldMotion.Inspect||next==HoldMotion.Reload);
  if(reset)supportTime=0;
  hold=next;site=treatment;
  reachWithItem=reaching&&(next==HoldMotion.Melee||next==HoldMotion.Throwable||next==HoldMotion.Device||next==HoldMotion.QuickUse);
  if(reset)remaining=0;
  else if(wasSplit!=Split)remaining=1;
  heldVisual=visual;
  usePalm=prop||hold==HoldMotion.World&&tuning!=null;
  contactDepth=usePalm?tuning["depth"]*.001f:0;
  assist=1;
  if(hold==HoldMotion.Melee||WorldReach||hold==HoldMotion.Released||LeftPrimary||
     (hold==HoldMotion.Treat&&site==TreatmentSite.LeftArm))assist=0;
  else if(hold==HoldMotion.Inspect){
   float span=(firstArm.c.src.position-secondArm.c.src.position).magnitude;
   assist=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.50f,span));
  }
  else if(hold==HoldMotion.Throwable||hold==HoldMotion.Consume||hold==HoldMotion.Treat||hold==HoldMotion.Device||hold==HoldMotion.QuickUse){
   // The support hand can pull a pin or a cap, then go its own way.
   float span=(firstArm.c.src.position-secondArm.c.src.position).magnitude;
   assist=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.14f,.31f,span));
  }
  return reset;
 }
 float Participation(Chain arm)=>arm==Primary?1:assist;

 Vector3 ShoulderDelta(Chain arm){
  var v=arm.c.src.position-arm.a.src.position;
  float length=Vector3.Distance(arm.a.bind,arm.b.bind)+Vector3.Distance(arm.b.bind,arm.c.bind);
  float ratio=length>.01f?Mathf.Min(1,(arm.upper+arm.lower)/length):1;
  return arm.a.dst.position-arm.a.src.position+v*(ratio-1);
 }
 static Vector3 Delta(Link point)=>point.dst.position-point.src.position;
 Vector3 BodyDelta(Vector3 neutral){
  var target=hold==HoldMotion.Consume?TreatmentSite.Head:site;
  Link point=null,other=null;
  switch(target){
   case TreatmentSite.Head:point=useHead;break;
   case TreatmentSite.Chest:point=useChest;break;
   case TreatmentSite.Stomach:point=root;other=useChest;break;
   case TreatmentSite.LeftLeg:point=leftLeg?.a;other=leftLeg?.b;break;
   case TreatmentSite.RightLeg:point=rightLeg?.a;other=rightLeg?.b;break;
   case TreatmentSite.LeftArm:point=firstArm.a;other=firstArm.b;break;
   case TreatmentSite.RightArm:point=secondArm.a;other=secondArm.b;break;
   default:return neutral;
  }
  if(point==null)return neutral;
  var pos=Primary.c.src.position;
  Vector3 at=point.src.position,offset=Delta(point);
  if(other!=null){
   var line=other.src.position-at;
   float t=Mathf.Clamp01(Vector3.Dot(pos-at,line)/Mathf.Max(line.sqrMagnitude,1e-6f));
   at+=line*t;offset=Vector3.Lerp(offset,Delta(other),t);
  }
  // Preserve the host animation's approach and departure, including a cup's
  // own spacing from the face. Never force the wrist onto a facial landmark.
  float mix=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.20f,.42f,(pos-at).magnitude));
  return Vector3.Lerp(neutral,offset,mix);
 }
 Vector3 HoldOffset(float strength){
  heightWeight=Mathf.Clamp01(strength);
  Vector3 target;
  if(!Single)target=FitHeldPose(strength);
  else if(hold==HoldMotion.Melee)target=Vector3.zero;
  else{
   // Keep elbow space consistent with the shoulder-relative wrist target.
   // A released support hand must never steer the trigger arm.
   if(hold==HoldMotion.Reload||hold==HoldMotion.Inspect) poleBlend=heightWeight;
   target=ShoulderDelta(Primary);
   if(hold==HoldMotion.Consume||hold==HoldMotion.Treat||hold==HoldMotion.Device&&site==TreatmentSite.Head)target=BodyDelta(target);
   target*=Mathf.Clamp01(strength);
  }
  if(!heldVisual||!Split&&remaining==0&&!SharedHold)return target;
  // Blend only the change of reference frame. Holding still adds no latency.
  var local=Quaternion.Inverse(Anchor.rotation)*target;
  if(remaining==1)transition=previousOffset-local;
  if(remaining>0){
   remaining=Mathf.MoveTowards(remaining,0,Mathf.Max(0,step)/.12f);
   local+=transition*Mathf.SmoothStep(0,1,remaining);
   target=Anchor.rotation*local;
  }
  previousOffset=local;
  return target;
 }
 // Capture the previous translation in actor space so a change of hand
 // ownership never teleports the support wrist during the transition.
 void ResolveSupport(){
  supportDelta=Vector3.zero;
  if(!heldVisual||firstArm==null||LeftPrimary)return;
  if(!Split&&!SharedHold&&supportTime==0&&!supportChanged){
   supportDelta=SupportTarget(firstArm);return;
  }
  var inverse=Quaternion.Inverse(Anchor.rotation);
  var shift=SupportShift();
  var local=inverse*(SupportTarget(firstArm)+shift);
  if(supportChanged){supportTime=.12f;armTransition=lastSupport-local;}
  if(supportTime>0){
   supportTime=Mathf.Max(0,supportTime-step);
   local+=armTransition*Mathf.SmoothStep(0,1,supportTime/.12f);
  }
  lastSupport=local;
  supportDelta=Anchor.rotation*local-shift;
 }
 Vector3 ArmTranslation(Chain arm){
  if(arm==firstArm&&hold==HoldMotion.Treat&&site==TreatmentSite.LeftArm)return Vector3.zero;
  if(arm==firstArm&&heldVisual&&!LeftPrimary)return supportDelta;
  if(arm!=Primary&&Single)return Vector3.zero;
  return HandOffset+(arm.c.src.position-ItemPivot)*(ItemScale-1);
 }
 Vector3 SupportTarget(Chain arm){
  if(WorldReach)return Vector3.zero;
  var common=HandOffset+(arm.c.src.position-ItemPivot)*(ItemScale-1);
  if(hold==HoldMotion.Reload||hold==HoldMotion.Inspect){
   // The free hand travels to the rig in its own shoulder space. At the
   // receiver it shares the firearm's scale and translation again.
   float distance=(arm.c.src.position-Primary.c.src.position).magnitude;
   float away=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.24f,.47f,distance));
   return Vector3.Lerp(common,ShoulderDelta(arm)*heightWeight,away);
  }
  return common*assist;
 }
}
}
