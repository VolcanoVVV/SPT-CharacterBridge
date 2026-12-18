using System;
using UnityEngine;

namespace com.volcano.characterbridge {
// A binocular fixation on the role-defined gaze shapes. No random
// draws per frame, camera dependencies, bone changes or shared mesh writes.
internal sealed class EyeMicromotion {
 readonly SkinnedMeshRenderer skin;
 readonly System.Random random;
 readonly int[] look;
 readonly int blinkL,blinkR;
 float time,outward,hold,back,amountX,amountY;
 int x,y;
 float appliedX,appliedY;
 public bool Active=>appliedX>0||appliedY>0;
 internal const float MinSeconds=3,MaxSeconds=10,DefaultMin=4,DefaultMax=5;
 readonly RoleSettings.Gaze gaze;
 readonly bool continuous;
 float sample,elapsed;
 internal static Vector2 Interval(Vector2 seconds){
  float Bound(float v,float fallback)=>float.IsNaN(v)||float.IsInfinity(v)?fallback:Mathf.Clamp(v,MinSeconds,MaxSeconds);
  if(seconds.x==0&&seconds.y==0)return new Vector2(DefaultMin,DefaultMax);
  float a=Bound(seconds.x,DefaultMin),b=Bound(seconds.y,DefaultMax);
  return new Vector2(Mathf.Min(a,b),Mathf.Max(a,b));
 }
 Vector2 from,target;
 float travel,duration;
 bool started;

 public static EyeMicromotion Create(RoleSettings role,SkinnedMeshRenderer skin,int seed){
  if(!skin||!skin.sharedMesh||role?.gaze==null||role.controls==null||
     !Array.Exists(role.controls,c=>c.target=="eyeMotion"))return null;
  var indices=Array.ConvertAll(role.gaze.channels,skin.sharedMesh.GetBlendShapeIndex);
  foreach(int i in indices)if(i<0)return null;
  return new EyeMicromotion(skin,indices,seed,role.gaze);
 }
 EyeMicromotion(SkinnedMeshRenderer renderer,int[] indices,int seed,RoleSettings.Gaze settings){
  gaze=settings;continuous=gaze.continuous;
  skin=renderer;look=indices;
  blinkL=skin.sharedMesh.GetBlendShapeIndex("L_blink_pose");
  blinkR=skin.sharedMesh.GetBlendShapeIndex("R_blink_pose");
  // Keep the existing blink / ear random stream unchanged.
  random=new System.Random(seed ^ 0x4E5913);
  if(continuous)sample=Range(0,1);else Next();
 }
 float Range(float lo,float hi)=>Mathf.Lerp(lo,hi,(float)random.NextDouble());
 void Next(){
  time=-Range(2.1f,4.3f);
  outward=Range(.055f,.085f);
  hold=Range(2f,4f);
  back=Range(.24f,.36f);
  x=look[random.Next(2)];y=look[2+random.Next(2)];
  // Unity blend-shape weights are on a 0..100 scale. The downward key
  // travels farther than the upward key on this mesh.
  amountX=Range(3.6f,5.6f);
  amountY=Range(.35f,1.7f)*(y==look[3] ? .63f : 1f);
 }
 // Undo just our own contribution before another animation samples the pose.
 public void Clear(){
  if(!Active)return;
  if(skin){
   if(Mathf.Approximately(skin.GetBlendShapeWeight(x),appliedX))skin.SetBlendShapeWeight(x,0);
   if(Mathf.Approximately(skin.GetBlendShapeWeight(y),appliedY))skin.SetBlendShapeWeight(y,0);
  }
  appliedX=appliedY=0;
 }
 bool Closed(int index)=>index>=0&&skin.GetBlendShapeWeight(index)>1f;
 // Absolute points in the same unit disk. The previous fixation is the
 // start of the next saccade, never an offset added to the next target.
 void Continuous(float dt,float strength){
  if(strength<=0||dt>.35f){
   started=false;from=target=Vector2.zero;elapsed=travel=0;
   return;
  }
  foreach(int i in look)if(Mathf.Abs(skin.GetBlendShapeWeight(i))>.0001f)return;
  dt=Mathf.Max(0,dt);
  // Measure onset to onset. Keep the same percentile if F12 changes mid-wait.
  var scheduledRange=Interval(gaze.intervalSeconds);
  float interval=Mathf.Lerp(scheduledRange.x,scheduledRange.y,sample);
  elapsed+=dt;
  if(!Closed(blinkL)&&!Closed(blinkR)){
   travel+=dt;
   if(elapsed>=interval){
    from=target;
    float angle=Range(0,2*Mathf.PI);
    target=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*Mathf.Sqrt(Range(0,1));
    // Carry frame rounding only. A blink or a shorter live setting cannot
    // cause a burst of catch-up moves.
    elapsed=elapsed-interval<dt?elapsed-interval:0;
    travel=elapsed;
    duration=Range(.065f,.105f);
    sample=Range(0,1);
    started=true;
   }
  }
  if(!started)return;
  Vector2 point=Vector2.Lerp(from,target,Mathf.SmoothStep(0,1,travel/duration));
  float gain=Mathf.Clamp(strength,0,RoleControl.MaxEyeMotion);
  var extent=gaze.excursion;
  if(extent==Vector4.zero)extent=Vector4.one*5f;
  int horizontal=point.x<0?0:1,vertical=point.y>0?2:3;
  x=look[horizontal];y=look[vertical];
  appliedX=Mathf.Abs(point.x)*extent[horizontal]*gain;
  appliedY=Mathf.Abs(point.y)*extent[vertical]*gain;
  skin.SetBlendShapeWeight(x,appliedX);
  skin.SetBlendShapeWeight(y,appliedY);
 }
 public void Tick(float dt,float strength){
  if(continuous){Continuous(dt,strength);return;}
  if(strength<=0||dt>.35f){
   if(time>=0)Next();
   return;
  }
  bool pending=time<0;
  time+=Mathf.Max(0,dt);
  if(time<0)return;
  float startReturn=outward+hold;
  if(time>=startReturn+back){Next();return;}
  // Blinks may delay the onset, but should never break an existing fixation.
  // Explicit gaze animation still has priority throughout the entire cycle.
  bool busy=pending&&(Closed(blinkL)||Closed(blinkR));
  foreach(int i in look)busy|=Mathf.Abs(skin.GetBlendShapeWeight(i))>.0001f;
  if(busy){
   if(pending)time=-Range(.22f,.52f);
   else Next(); // Interrupted in flight: don't immediately replay the same glance.
   return;
  }
  float a=Mathf.SmoothStep(0,1,time/outward)*(1-Mathf.SmoothStep(0,1,(time-startReturn)/back));
  a*=Mathf.Clamp(strength,0f,RoleControl.MaxEyeMotion);
  appliedX=amountX*a;appliedY=amountY*a;
  skin.SetBlendShapeWeight(x,appliedX);
  skin.SetBlendShapeWeight(y,appliedY);
 }
}
}

