using System;
using UnityEngine;

namespace com.volcano.characterbridge {
// Final visual pass after host retargeting and any optional action. Targets and
// bone lengths always come from FK. Only the ground estimates and pole directions persist.
public sealed partial class ActionGrounding {
 sealed class Foot {
  public Transform hip,knee,ankle;
  public Vector3 forward,goal,normal;
  public float sole,floor,upper,lower;
  public bool valid;
  public float candidate,accepted,held,lost,speed;
  public Vector3 previousPole,previousProbe;
  public void Reset(){valid=false;held=lost=speed=0;previousPole=Vector3.zero;}
  public void Accept(float plane,Vector3 up,Vector3 probe,float dt,bool dancing){
   if(!valid||dt>.15f||(probe-previousProbe).sqrMagnitude>.45f*.45f){
    Reset();valid=true;floor=accepted=plane;normal=up;
   }
   var stride=probe-previousProbe;
   bool moving=dancing&&stride.x*stride.x+stride.z*stride.z>Mathf.Max(.000036f,.09f*dt*dt);
   previousProbe=probe;lost=0;
   float delta=Mathf.Abs(plane-accepted);
   // An ankle or toe grazing the lip can alternate between two valid planes.
   // Require a consistent new level, even for the currently loaded foot.
   if(delta>.045f){
    if(Mathf.Abs(candidate-plane)>.032f){candidate=plane;held=0;}
    held+=Mathf.Min(.02f,dt);
    if(held<(moving?.018f:.035f)){
     // Keep converging to the last confirmed surface while a new one is pending.
     plane=accepted;up=normal;
    }else held=0;
   }else held=0;
   accepted=plane;
   normal=Vector3.Slerp(normal,up,1-Mathf.Exp(-24*dt));
   floor=Mathf.SmoothDamp(floor,plane,ref speed,moving?.021f:dancing?.04f:.05f,moving?5.5f:4f,dt);
   if(Mathf.Abs(plane-floor)<.0004f){floor=plane;speed=0;}
  }
  public Quaternion facing;
  public float ReachLimit(){
   Vector3 d=goal-hip.position;
   float length=upper+lower;
   return d.y+Mathf.Sqrt(Mathf.Max(0,length*length-d.x*d.x-d.z*d.z));
  }
  public void Solve(float dt){
   Vector3 start=hip.position,axis=goal-start;
   float distance=axis.magnitude;
   if(distance<.0001f)return;
   axis/=distance;
   float d=Mathf.Clamp(distance,Mathf.Abs(upper-lower)+.00001f,upper+lower);
   // Use the original bend plane. A straight leg has no stable plane, so
   // recover its anatomical forward direction from the thigh bind pose.
   var line=ankle.position-start;
   var bend=Vector3.ProjectOnPlane(knee.position-start,line);
   var front=Vector3.ProjectOnPlane(hip.rotation*forward,axis);
   float strength=bend.magnitude;
   bend=Vector3.ProjectOnPlane(bend,axis);
   if(front.sqrMagnitude>1e-7f){
    if(Vector3.Dot(bend,front)<0&&strength<.06f)bend=-bend;
    bend=Vector3.Slerp(front.normalized,bend.normalized,Mathf.InverseLerp(.012f,.06f,strength));
   }
   if(bend.sqrMagnitude<1e-8f)return;
   var last=Vector3.ProjectOnPlane(previousPole,axis);
   if(last.sqrMagnitude>.1f&&strength<.06f&&Vector3.Dot(last,front)>0)
    bend=Vector3.Slerp(last.normalized,bend.normalized,1-Mathf.Exp(-22*dt));
   previousPole=bend.normalized;
   float x=(d*d+upper*upper-lower*lower)/(2*d);
   var joint=start+axis*x+bend.normalized*Mathf.Sqrt(Mathf.Max(0,upper*upper-x*x));
   hip.rotation=Quaternion.FromToRotation(knee.position-start,joint-start)*hip.rotation;
   knee.rotation=Quaternion.FromToRotation(ankle.position-knee.position,start+axis*d-knee.position)*knee.rotation;
   ankle.rotation=facing;
  }
 }
 Foot[] feet;
 readonly RaycastHit[] hits=new RaycastHit[16];
 float authoredAir;
 bool fullBody;
 void InitFeet(Transform[] bones,Matrix4x4[] bind){
  feet=new Foot[2];
  int Index(string name)=>Array.FindIndex(bones,b=>b&&b.name==name);
  for(int i=0;i<2;i++){
   var l=legs[i];int a=Index(l.start),b=Index(l.mid),c=Index(l.end);
   if(a<0||b<0||c<0||!bones[b].IsChildOf(bones[a])||!bones[c].IsChildOf(bones[b])){feet=null;return;}
   feet[i]=new Foot{hip=bones[a],knee=bones[b],ankle=bones[c],forward=bind[a].MultiplyVector(Vector3.forward).normalized};
  }
 }
 public void BeginPose(){authoredAir=0;fullBody=false;}
 float Sole(int side,float scale){
  float y=float.PositiveInfinity;
  foreach(var p in probes)if(p.side==side)y=Mathf.Min(y,p.Low(scale));
  return y;
 }
 // Equivalent vertical clearance at the ankle, taking the slope across
 // the entire shoe into account. Horizontal treads use the cheaper Y path.
 float PlaneLow(int side,float scale,Vector3 normal){
  if(normal.y>.99995f)return Sole(side,scale);
  var center=feet[side].ankle.position;
  var axis=normal/normal.y;
  float y=float.PositiveInfinity;
  foreach(var p in probes)if(p.side==side){
   if(p.sole==null)y=Mathf.Min(y,Vector3.Dot(axis,p.joint.position-center)-p.clearance*scale);
   else{
    var matrix=p.joint.localToWorldMatrix;
    foreach(var v in p.sole)y=Mathf.Min(y,Vector3.Dot(axis,matrix.MultiplyPoint3x4(v)-center));
   }
  }
  return center.y+y;
 }
 bool Cast(Vector3 origin,int mask,Transform actor,out RaycastHit best){
  best=default;
  int count=Physics.RaycastNonAlloc(origin,Vector3.down,hits,.76f,mask,QueryTriggerInteraction.Ignore);
  float nearest=float.PositiveInfinity;
  for(int i=0;i<count;i++){
   var hit=hits[i];
   if(hit.distance>=nearest||hit.normal.y<.65f||!hit.collider)continue;
   var t=hit.collider.transform;
   if(t.IsChildOf(model)||(actor&&t.IsChildOf(actor)))continue;
   if(hit.rigidbody&&!hit.rigidbody.isKinematic)continue;
   best=hit;nearest=hit.distance;
  }
  return nearest<float.PositiveInfinity;
 }
 bool Measure(int i,float baseY,float dt,int mask,Transform actor){
  var foot=feet[i];
  var origin=foot.ankle.position;
  origin.y=baseY+.36f;
  bool found=Cast(origin,mask,actor,out var hit);
  // A toe can already be on a higher tread while the heel is over the edge.
  foreach(var p in probes)if(p.side==i&&p.joint!=foot.ankle){
   var toe=p.joint.position;toe.y=origin.y;
   if(Cast(toe,mask,actor,out var h)&&(!found||h.point.y>hit.point.y+.025f))hit=h;
   else continue;
   found=true;
  }
  if(!found){
   foot.lost+=dt;
   if(foot.valid&&foot.lost<=.065f)return true;
   foot.Reset();return false;
  }
  float plane=origin.y+Vector3.Dot(hit.normal,hit.point-origin)/hit.normal.y;
  foot.Accept(plane,hit.normal,origin,dt,fullBody);
  return true;
 }
 public void Plant(float dt,int mask,Transform actor,bool grounded){
  if(feet==null)return;
  dt=Mathf.Clamp(dt,.0001f,.2f);
  if(!grounded||mask==0){
   foreach(var f in feet)f.Reset();
   return;
  }
  float scale=model.lossyScale.y;
  for(int i=0;i<2;i++)feet[i].sole=Sole(i,scale);
  float lowest=Mathf.Min(feet[0].sole,feet[1].sole);
  float baseY=lowest-authoredAir;
  // Measure both feet before choosing a supporting surface.
  bool left=Measure(0,baseY,dt,mask,actor);
  bool right=Measure(1,baseY,dt,mask,actor);
  if(!left||!right){
   // At an edge only the supporting foot needs a surface. Never pull the
   // airborne foot down to an unrelated ledge or solve against a stale hit.
   if(fullBody&&left!=right){
    var support=feet[left?0:1];
    if(support.sole-lowest<.025f){
     var y=PlaneLow(left?0:1,scale,support.normal);
     model.position+=Vector3.up*Mathf.Clamp(support.floor+authoredAir-y,-.24f,.24f);
    }
   }
   return;
  }
  float ground=Mathf.Min(feet[0].floor,feet[1].floor);
  // Preserve host torso placement for ordinary movement. Lower it only
  // when the supporting leg cannot reach. Full-body clips supply their own pose.
  float pelvis=fullBody?ground-baseY:0;
  for(int i=0;i<2;i++){
   var f=feet[i];
   float lift=f.sole-lowest;
   // Host locomotion may already contain the height of this step.
   if(!fullBody)lift=Mathf.Max(0,lift-(f.floor-ground));
   else lift*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.015f,.05f,lift));
   float air=lift+authoredAir;
   float contact=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.01f,.10f,air));
   var old=f.ankle.rotation;
   var tilt=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,f.normal),32);
   f.facing=Quaternion.Slerp(old,tilt*old,contact);
   f.ankle.rotation=f.facing;
   float y=PlaneLow(i,scale,f.normal);
   f.ankle.rotation=old;
   f.goal=f.ankle.position+Vector3.up*(f.floor+air-y);
   f.upper=Vector3.Distance(f.hip.position,f.knee.position);
   f.lower=Vector3.Distance(f.knee.position,f.ankle.position);
   pelvis=Mathf.Min(pelvis,f.ReachLimit());
  }
  model.position+=Vector3.up*Mathf.Clamp(pelvis,-.38f,.36f);
  foreach(var foot in feet)if((foot.ankle.position-foot.goal).sqrMagnitude>1e-9f||Quaternion.Angle(foot.facing,foot.ankle.rotation)>.01f)foot.Solve(dt);
 }
}
}
