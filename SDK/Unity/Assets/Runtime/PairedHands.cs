using System.Collections.Generic;
using UnityEngine;

namespace com.volcano.characterbridge {
// An authored contact window in a four-second gesture. Target the inner
// knuckles rather than the wrists, which must stay on opposite sides.
internal sealed class PairedHands {
 sealed class Arm {
  public Transform upper,elbow,hand,index,middle,indexEnd,middleEnd,thumb,thumbEnd;
  public bool Bind(Dictionary<string,Transform> map,string side){
   bool Bone(string key,out Transform t)=>map.TryGetValue(key+"_"+side,out t)&&t;
   Bone("thumb_01",out thumb);Bone("thumb_03",out thumbEnd);
   return Bone("upperarm",out upper)&&Bone("lowerarm",out elbow)&&Bone("hand",out hand)&&
    Bone("index_01",out index)&&Bone("middle_01",out middle)&&
    Bone("index_03",out indexEnd)&&Bone("middle_03",out middleEnd)&&
    elbow.IsChildOf(upper)&&hand.IsChildOf(elbow)&&index.IsChildOf(hand)&&middle.IsChildOf(hand);
  }
  public float Length=>Vector3.Distance(upper.position,elbow.position)+Vector3.Distance(elbow.position,hand.position);
  public float Pitch=>Mathf.Min(Vector3.Distance(index.position,middle.position),
    Vector3.Distance(index.position,indexEnd.position)*.38f);
  public void Fingers(Vector3 pivot,Vector3 forward,Vector3 right,Vector3 up,float width,float side,float mix){
   // Gloves with different phalanx lengths can put the middle finger inside
   // the index. Spread at the knuckles only, retaining the distal curl.
   Vector3 pair=middle.position-index.position;
   Vector3 apart=pair.normalized;
   float gap=Vector3.Dot(middleEnd.position-indexEnd.position,apart);
   float add=Mathf.Max(0,width*.93f-gap)*.5f;
   void Aim(Transform origin,Transform end,Vector3 desired,float cap){
    Vector3 v=end.position-origin.position;
    if(v.sqrMagnitude<1e-8f||desired.sqrMagnitude<1e-8f)return;
    var rotation=Quaternion.FromToRotation(v,desired);
    origin.rotation=Quaternion.RotateTowards(Quaternion.identity,rotation,cap*mix)*
      origin.rotation;
   }
   if(add>0&&pair.sqrMagnitude>.000001f){
    Aim(index,indexEnd,indexEnd.position-index.position-apart*add*mix,6);
    Aim(middle,middleEnd,middleEnd.position-middle.position+apart*add*mix,6);
   }
   if(!thumb||!thumbEnd||!thumbEnd.IsChildOf(thumb)||!thumb.IsChildOf(hand))return;
   // Offset the opposed thumbs in depth. Leave the hinge and tip rotations intact.
   var point=pivot+width*((right*.53f+up*.23f)*side-forward*(side>0?.82f:1.78f));
   var delta=point-thumb.position;
   var current=thumbEnd.position-thumb.position;
   Aim(thumb,thumbEnd,Vector3.Slerp(current,delta,mix),33);
  }
  public void Fit(Vector3 target,Vector3 pole,float alpha){
   var a=upper.position;var b=elbow.position;var c=hand.position;
   float u=Vector3.Distance(a,b),v=Vector3.Distance(b,c);
   if(u<.02f||v<.02f)return;
   var saved=hand.rotation;
   var goal=c+target-index.position;
   var direction=goal-a;float d=direction.magnitude;
   if(d<.001f)return;
   direction/=d;
   d=Mathf.Clamp(d,Mathf.Abs(u-v)+.0001f,(u+v)*.995f);
   float along=(u*u-v*v+d*d)/(2*d);
   var bend=Vector3.ProjectOnPlane(b-a,direction);
   if(bend.sqrMagnitude<.0001f)bend=Vector3.ProjectOnPlane(pole,direction);
   if(bend.sqrMagnitude<1e-8f)return;
   var next=a+along*direction+bend.normalized*Mathf.Sqrt(Mathf.Max(0,u*u-along*along));
   var restU=upper.localRotation;var restV=elbow.localRotation;
   upper.rotation=Quaternion.FromToRotation(b-a,next-a)*upper.rotation;
   elbow.rotation=Quaternion.FromToRotation(hand.position-elbow.position,a+d*direction-elbow.position)*elbow.rotation;
   if(alpha<1){
    upper.localRotation=Quaternion.Slerp(restU,upper.localRotation,alpha);
    elbow.localRotation=Quaternion.Slerp(restV,elbow.localRotation,alpha);
   }
   hand.rotation=saved;
  }
 }
 readonly Arm l=new Arm(),r=new Arm();
 Transform pelvis;
 public static PairedHands Bind(ClipData data,Dictionary<string,Transform> map){
  if(!data.pairedHands)return null;
  var pose=new PairedHands();
  return map.TryGetValue("pelvis",out pose.pelvis)&&pose.pelvis&&pose.l.Bind(map,"l")&&pose.r.Bind(map,"r")?pose:null;
 }
 public void Apply(float time,float mix){
  if(time<=.76f||time>=3.27f||mix<=0)return;
  float a=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.76f,1.205f,time))*
    Mathf.SmoothStep(0,1,Mathf.InverseLerp(3.27f,2.795f,time))*Mathf.Clamp01(mix);
  var chest=(l.upper.position+r.upper.position)*.5f;
  var right=(r.upper.position-l.upper.position).normalized;
  var forward=Vector3.Cross(right,chest-pelvis.position).normalized;
  if(forward.sqrMagnitude<.95f)return;
  var up=Vector3.Cross(forward,right);
  float span=(l.Length+r.Length)*.5f;
  float pitch=Mathf.Clamp((l.Pitch+r.Pitch)*.5f,span*.028f,span*.055f);
  var center=(l.index.position+r.index.position)*.5f;
  var contact=chest+forward*(span*.715f)+up*Mathf.Clamp(Vector3.Dot(center-chest,up),-span*.18f,span*.035f)
   +right*Mathf.Clamp(Vector3.Dot(center-chest,right),-span*.05f,span*.05f);
  var offset=(right*.505f+forward*.135f-up*.675f)*pitch;
  l.Fit(contact-offset,-right-up*.8f,a);
  r.Fit(contact+offset,right+up*.3f,a);
  l.Fingers(contact,forward,right,up,pitch,1,a);
  r.Fingers(contact,forward,right,up,pitch,-1,a);
 }
}
}
