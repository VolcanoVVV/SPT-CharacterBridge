using UnityEngine;

namespace CharacterBridge {
// Motion semantics belong to the host. These values carry no game object IDs
// or references to the host's inventory, physics, or animation controllers.
public enum HoldMotion { Shared, Melee, Throwable, Consume, Treat, Reload, Inspect, Interact, World, Released }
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
  var pivot=reachShoulder.dst;
  var lever=upper.position-pivot.position;
  var ray=goal-pivot.position;
  float a=lever.magnitude,b=ray.magnitude;
  if(a<.01f||b<.01f)return;
  float angle=Vector3.Angle(lever,ray);
  float allowed=Mathf.Acos(Mathf.Clamp((a*a+b*b-radius*radius)/(2*a*b),-1,1))*Mathf.Rad2Deg;
  float turn=Mathf.Clamp(angle-allowed,0,14)*P.ik;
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
 bool Single=>hold==HoldMotion.Melee||hold==HoldMotion.Throwable||hold==HoldMotion.Consume||hold==HoldMotion.Treat||Split;
 bool WorldReach=>hold==HoldMotion.World||hold==HoldMotion.Interact||reachWithItem;
 Chain Primary=>LeftPrimary?firstArm:secondArm;
 public HoldMotion CurrentHold=>hold;

 // World translation needed to put an authored grip at the achieved palm.
 // Late reads account for terrain and garment corrections after Pose.
 Vector3 GripOffset(Chain arm){
  float scale=Mathf.Lerp(1,ItemScale,P.ik);
  var wrist=arm.c;
  var delta=usePalm?arm.contact.GripTranslation(contactDepth,scale):wrist.dst.position-wrist.src.position;
  return delta-(wrist.src.position-ItemPivot)*(scale-1);
 }
 public Vector3 ItemOffset=>Single?GripOffset(Primary):HandOffset*P.ik;
 // Extra translation for a magazine still parented under the scaled firearm.
 internal Vector3 SupportWrist=>firstArm.c.dst.position;
 public Vector3 MagazineOffset=>hold==HoldMotion.Reload?GripOffset(firstArm)-ItemOffset:Vector3.zero;

 public void UpdateInteraction(Transform visual,HoldMotion motion,float height,float size,HandValues values,
                               float dt,int detail,MotionContacts.Quality quality,TreatmentSite treatment=TreatmentSite.Common,bool reaching=false){
  if(!visual&&motion!=HoldMotion.World)motion=HoldMotion.Released;
  bool held=motion!=HoldMotion.World&&motion!=HoldMotion.Released;
  if(!held){height=size=0;visual=null;}
  if(motion==HoldMotion.Melee||motion==HoldMotion.Throwable||motion==HoldMotion.Consume||motion==HoldMotion.Treat)
   size=0;
  bool contacts=values!=null&&values["palm"]>0&&SupportsHands&&P.ik>0&&detail<2&&quality!=MotionContacts.Quality.Legacy;
  prop=contacts?visual:null;tuning=contacts?values:null;step=dt;
  precision=quality==MotionContacts.Quality.Low?0:detail>0||quality==MotionContacts.Quality.Medium?1:2;
  try{Pose(height,size,held,motion,visual,treatment,reaching);}
  finally{prop=null;tuning=null;}
 }

 void BeginHold(HoldMotion next,Transform visual,TreatmentSite treatment,bool reaching){
  if(firstArm==null||secondArm==null||P.ik<=0||secondArm.c.src!=dominantWrist)next=HoldMotion.Shared;
  bool reset=!visual||visual!=heldVisual||step>.2f||step<0;
  bool wasSplit=Split;
  supportChanged=!reset&&next!=hold&&(wasSplit||next==HoldMotion.Interact||next==HoldMotion.Inspect||next==HoldMotion.Reload);
  if(reset)supportTime=0;
  hold=next;site=treatment;
  reachWithItem=reaching&&(next==HoldMotion.Melee||next==HoldMotion.Throwable);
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
  else if(hold==HoldMotion.Throwable||hold==HoldMotion.Consume||hold==HoldMotion.Treat){
   // The support hand can pull a pin or a cap, then go its own way.
   float span=(firstArm.c.src.position-secondArm.c.src.position).magnitude;
   assist=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.14f,.31f,span));
  }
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
   target=ShoulderDelta(Primary);
   if(hold==HoldMotion.Consume||hold==HoldMotion.Treat)target=BodyDelta(target);
   target*=Mathf.Clamp01(strength);
  }
  if(!heldVisual||!Split&&remaining==0&&hold!=HoldMotion.Shared)return target;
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
  if(!Split&&hold!=HoldMotion.Shared&&supportTime==0&&!supportChanged){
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
