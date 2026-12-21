using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed partial class Rig {
 // Standard PMX wrist twist: one full-roll joint followed by the three
 // append joints. They are siblings of the palm, not links in the IK chain.
 sealed class ForearmRoll {
  readonly Transform fore,palm;
  readonly Transform[] joints;
  readonly Quaternion[] rest;
  readonly Quaternion inversePalm;
  readonly Vector3 axis;
  readonly Transform host,guide;
  readonly Quaternion inverseGuide;
  readonly Vector3 hostAxis;
  float previous;
  float support;
  bool continuous;

  public static ForearmRoll Bind(Chain arm,Transform[] bones,Profile p,
    Dictionary<string,(Transform,Matrix4x4)> refs){
   var fore=arm.b.dst;var palm=arm.c.dst;
   if(palm.parent!=fore)return null;
   var span=palm.localPosition;
   float length2=span.sqrMagnitude;
   if(length2<1e-10f)return null;
   var group=FindGroup(bones,p,fore,palm,span,length2);
   // A direct, unsplit support arm still needs a share of native roll.
   // Never guess which of its other children might be a twist bone.
   if(group==null){
    var scale=fore.lossyScale;
    if(arm.c.src.name!="Base HumanLPalm"||scale.x<=0||
       Mathf.Abs(scale.x-scale.y)>scale.x*.001f||Mathf.Abs(scale.x-scale.z)>scale.x*.001f)return null;
   }
   return new ForearmRoll(arm,group,refs);
  }

  static Transform[] FindGroup(Transform[] bones,Profile p,Transform fore,Transform palm,Vector3 span,float length2){
   // Do not infer the rig from names, or touch a sleeve/animation track.
   var group=new Transform[4];var at=new float[4];
   int count=0,last=-1;
   for(int i=0;i<bones.Length;i++){
    var t=bones[i];
    if(t==palm||t.parent!=fore||t.childCount!=0)continue;
    var v=t.localPosition;
    float u=Vector3.Dot(span,v)/length2;
    if(u<=0||u>=1||(v-u*span).sqrMagnitude>length2*1e-6f)continue;
    if(count==4||count>0&&i!=last+1)return null;
    group[count]=t;at[count++]=u;last=i;
   }
   // Bind order is significant. The full-roll pivot lies between the
   // second and third partial pivots, not at the end of the forearm.
   if(count!=4||at[1]>=at[2]||at[0]<=at[2]||at[0]>=at[3]||
      Mathf.Abs(at[1]+at[3]-2*at[2])>.015f||at[3]-at[1]<.25f)return null;
   var motion=p.art?.role?.performance;
   foreach(var joint in group){
    string key=joint.name;
    if(p.joints.Any(j=>j.source==key)||p.secondary?.Any(s=>s.bone==key)==true||
       motion?.tracks?.Any(t=>t.target==key)==true||
       motion?.morphs?.Any(m=>m.bones?.Any(b=>b.bone==key)==true)==true)return null;
   }
   return group;
  }

  ForearmRoll(Chain arm,Transform[] group,Dictionary<string,(Transform,Matrix4x4)> refs){
   fore=arm.b.dst;
   joints=group;
   if(group!=null)rest=Array.ConvertAll(group,t=>t.localRotation);
   palm=arm.c.dst;inversePalm=Quaternion.Inverse(palm.localRotation);
   axis=palm.localPosition.normalized;
   // The native split forearm supplies a hemisphere reference even on
   // the very first frame of a grip near the +/-180 degree boundary.
   host=arm.b.src;
   var part=arm.c.src.parent;
   if(part&&part!=host&&part.IsChildOf(host)&&refs.TryGetValue(part.name,out var basis)&&basis.Item1==part){
    guide=part;
    var bind=refs[host.name].Item2;
    inverseGuide=Quaternion.Inverse(basis.Item2.rotation)*bind.rotation;
    Vector3 offset=refs[arm.c.src.name].Item2.GetColumn(3)-bind.GetColumn(3);
    hostAxis=Quaternion.Inverse(bind.rotation)*offset.normalized;
   }
  }

  static float Roll(Quaternion delta,Vector3 axis,float reference){
   float s=delta.x*axis.x+delta.y*axis.y+delta.z*axis.z;
   if(s*s+delta.w*delta.w<1e-8f)return reference;
   float angle=2*Mathf.Rad2Deg*Mathf.Atan2(s,delta.w);
   return reference+Mathf.DeltaAngle(reference,angle);
  }

  float Measure(){
   float hint=guide?Roll(Quaternion.Inverse(host.rotation)*guide.rotation*inverseGuide,hostAxis,0):previous;
   float angle=Roll(palm.localRotation*inversePalm,axis,hint);
   // The native guide itself wraps at 180. Stay on the same turn for
   // continuous support poses, even across repeated secondary passes.
   if(continuous&&Mathf.Abs(Mathf.DeltaAngle(previous,angle))<90)
    angle=previous+Mathf.DeltaAngle(previous,angle);
   // An item change or a discontinuous animation must not accumulate turns.
   if(Mathf.Abs(angle)>240)angle=Mathf.DeltaAngle(0,angle);
   previous=angle;
   return angle;
  }

  // Only once per absolute retarget, after contact IK. Apply() can also
  // run after springs and must never feed a corrected angle back into IK.
  public void Support(bool active,bool reset,float dt){
   if(reset){previous=0;continuous=false;support=active?1:0;}
   else support=Mathf.MoveTowards(support,active?1:0,dt/.12f);
   if(support<=0){continuous=false;return;}
   if(joints!=null){continuous=!reset;return;}
   float angle=Measure();
   continuous=true;
   // Equal split minimizes the larger of the two axial discontinuities
   // (elbow / wrist). Ease in for small corrections near the bind pose.
   float share=Mathf.Clamp(angle*.5f,-100,100)*Mathf.SmoothStep(0,1,Mathf.Abs(angle)/45)*support;
   if(Mathf.Abs(share)<.001f)return;
   var grip=palm.rotation;
   fore.rotation=Quaternion.AngleAxis(share,palm.position-fore.position)*fore.rotation;
   palm.rotation=grip;
  }

  public void Apply(){
   if(joints==null)return;
   float angle=Measure();
   for(int i=0;i<joints.Length;i++){
    float fraction=i==0?1:.25f*i;
    joints[i].localRotation=Quaternion.AngleAxis(angle*fraction,axis)*rest[i];
   }
  }
 }
 internal void UpdateForearms(){
  firstArm?.roll?.Apply();
  secondArm?.roll?.Apply();
 }
}
}
