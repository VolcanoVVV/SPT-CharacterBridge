using System;
using UnityEngine;

namespace com.volcano.characterbridge {
// All distances are measured in the original reference pose. Never infer stature
// from animated bounds (hats, heels, weapons, effects or a crouched pose).
public static class BodySize {
 public const float Min=.65f,Max=1.35f;
 public static float Normalize(float x)=>x>=Min&&x<=Max?Mathf.Round(x*1000f)*.001f:1f;
 public static bool Supported(float k)=>k>=.50f&&k<=1.55f;
 public static float Stature(float driverHead,float pelvis,float headSpan,float lift){
  float y=pelvis+lift+headSpan;
  return driverHead>1f&&driverHead<2.5f&&y>.5f&&y<2.6f?y/driverHead:0;
 }
 public static float Lift(float pelvis,float lift,float size,float host)=>
   lift*size+pelvis*(size-host);
 public static float EyeShift(float height,float k)=>Supported(k)&&height>.05f&&height<3f?
   Mathf.Max(.13f,height*k)-height:0;
 public static Vector3 Center(Transform t,Vector3 raw,float k)=>t.position+(raw-t.position)*k;
 public static bool Uniform(Vector3 v)=>v.x>0&&Mathf.Abs(v.y-v.x)<.0005f&&Mathf.Abs(v.z-v.x)<.0005f;
}
// Ownership is per actor, with no writes to shared prefabs or individual hit
// zones. Losing ownership never resets a different mod's scale to one.
public sealed class NativeSize : IDisposable {
 public readonly Transform Root;
 readonly Vector3 initial;
 Vector3 written;
 public float Ratio {get;private set;}=1f;
 public NativeSize(Transform root){Root=root;initial=written=root.localScale;}
 public bool Owned=>Root&&(Root.localScale-written).sqrMagnitude<1e-9f;
 public bool Includes(Transform t)=>t&&Root&&(t==Root||t.IsChildOf(Root));
 public bool CanApply(float k)=>Owned&&BodySize.Supported(k)&&BodySize.Uniform(Root.lossyScale)
  &&Mathf.Abs(Root.lossyScale.x-Ratio)<.002f;
 public bool Apply(float k){
  if(!CanApply(k))return false;
  if(Mathf.Abs(k-Ratio)<.00001f)return true;
  written=initial*k;Root.localScale=written;Ratio=k;
  Physics.SyncTransforms();
  return true;
 }
 public void Dispose(){
  if(Ratio!=1f&&Owned){Root.localScale=initial;Physics.SyncTransforms();}
  written=initial;Ratio=1;
 }
}
// Translate disjoint render anchors exactly once, including nested scope rigs.
// Restore local coordinates even if a parent moved during the render.
public sealed class ViewLift {
 struct Anchor {public Transform t,parent;public Vector3 start,placed;}
 readonly Anchor[] anchors=new Anchor[5];
 int count;
 public void Add(Transform t){
  if(!t)return;
  for(int i=count-1;i>=0;--i){
   var a=anchors[i].t;
   if(a==t||t.IsChildOf(a))return;
   if(a.IsChildOf(t))anchors[i]=anchors[--count];
  }
  if(count<anchors.Length)anchors[count++]=new Anchor{t=t,parent=t.parent,start=t.localPosition};
 }
 public void Move(float dy){
  for(int i=0;i<count;i++){
   var t=anchors[i].t;t.position+=Vector3.up*dy;anchors[i].placed=t.localPosition;
  }
 }
 public void Restore(){
  while(count>0){
   var a=anchors[--count];anchors[count]=default;
   if(a.t&&a.t.parent==a.parent&&(a.t.localPosition-a.placed).sqrMagnitude<1e-8f)a.t.localPosition=a.start;
  }
 }
}
}
