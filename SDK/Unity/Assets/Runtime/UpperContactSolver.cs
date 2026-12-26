using System;
using System.Collections.Generic;
using UnityEngine;
using M=CharacterBridge.MotionMath;
namespace CharacterBridge {
internal sealed class UpperContactSolver {
 readonly UpperContactProfile cfg;
 readonly float unit,limit;
 readonly IArmClearance guard;
 readonly SkinnedMeshRenderer skin;
 readonly Transform spine;
 readonly Matrix4x4 bind;
 readonly Arm[] arms;
 readonly Transform[] mount=new Transform[2];
 readonly Matrix4x4[] offsets=new Matrix4x4[2];
 readonly Vector3[] centers=new Vector3[2];
 readonly float[] pressure=new float[8],demand=new float[8];
 readonly int[] shape=new int[8];
 bool written;
 static float Ramp(float a,float b,float x)=>EquipmentProfile.Ramp(a,b,x);
 sealed class Arm {
  public Transform upper,elbow,hand;
  public readonly Transform[] finger=new Transform[15];
  // Valid for exactly one IK pass. Corrections move the wrist and invalidate every finger.
  public readonly Vector3[] points=new Vector3[15];
  int mask;
  public bool Has(int i)=>(mask&(1<<i))!=0;
  public void SampleFingers(in Matrix4x4 to){
   mask=0;
   for(int i=0;i<finger.Length;i++){
    var t=finger[i];if(!t)continue;
    points[i]=M.Point(to,t.position);mask|=1<<i;
   }
  }
  Quaternion a,b,c;
  bool saved;
  Quaternion biasUpper=Quaternion.identity,biasLower=Quaternion.identity;
  Vector3 prevWrist,prevElbow;
  public bool Returning=>prevWrist.sqrMagnitude+prevElbow.sqrMagnitude>1e-9f;
  public void Forget(){
   prevWrist=prevElbow=Vector3.zero;
   biasUpper=biasLower=Quaternion.identity;
  }
  // Smooth *corrections*, not the input animation. Keep both segment
  // lengths and the original absolute hand orientation during release.
  public void Finish(Matrix4x4 to,Vector3 startE,Vector3 startW,float dt,bool reset,float gain){
   if(gain<=0){Forget();return;}
   if(!saved&&!Returning)return;
   if(!saved)Begin();
   Vector3 de=to.MultiplyPoint3x4(elbow.position)-startE;
   Vector3 dw=to.MultiplyPoint3x4(hand.position)-startW;
   float delta=Mathf.Max((dw-prevWrist).magnitude,(de-prevElbow).magnitude);
   float f=reset?1:Mathf.Min(1,1.03f*dt/Mathf.Max(.00001f,delta));
   var nextUpper=Quaternion.Inverse(a)*upper.localRotation;
   var nextLower=Quaternion.Inverse(b)*elbow.localRotation;
   if(f<1){
    Quaternion world=hand.rotation;
    nextUpper=Quaternion.Slerp(biasUpper,nextUpper,f);
    nextLower=Quaternion.Slerp(biasLower,nextLower,f);
    upper.localRotation=a*nextUpper;elbow.localRotation=b*nextLower;
    hand.rotation=world;
   }
   biasUpper=nextUpper;biasLower=nextLower;
   prevWrist=to.MultiplyPoint3x4(hand.position)-startW;
   prevElbow=to.MultiplyPoint3x4(elbow.position)-startE;
   if(!Returning)Forget();
  }
  public static Arm Bind(Profile profile,Dictionary<string,Transform> map,string suffix){
   var palm=Array.Find(profile.palms??Array.Empty<Palm>(),x=>x!=null&&x.wrist=="hand_"+suffix);
   var limb=Array.Find(profile.chains,x=>x.end==(palm?.wrist??"hand_"+suffix));
   if(limb==null)return null;
   var a=new Arm();
   if(!map.TryGetValue(limb.start,out a.upper)||!map.TryGetValue(limb.mid,out a.elbow)||
      !map.TryGetValue(limb.end,out a.hand)||!a.hand.IsChildOf(a.elbow)||!a.elbow.IsChildOf(a.upper))return null;
   int i=0;
   foreach(var name in new[]{"thumb","index","middle","ring","pinky"})for(int j=1;j<=3;j++){
    string key=palm?.fingers!=null&&palm.fingers.Length==15?palm.fingers[i]:name+"_0"+j+"_"+suffix;
    if(!string.IsNullOrEmpty(key)&&map.TryGetValue(key,out var t)&&t.IsChildOf(a.hand))a.finger[i]=t;
    i++;
   }
   return a;
  }
  public void Restore(){
   if(!saved)return;
   if(upper)upper.localRotation=a;
   if(elbow)elbow.localRotation=b;
   if(hand)hand.localRotation=c;
   saved=false;
  }
  public void Begin(){a=upper.localRotation;b=elbow.localRotation;c=hand.localRotation;saved=true;}
  public void Fit(Vector3 e,Vector3 w){
   var old=hand.rotation;
   Vector3 p=upper.position;
   upper.rotation=Quaternion.FromToRotation(elbow.position-p,e-p)*upper.rotation;
   upper.localRotation=Quaternion.RotateTowards(a,upper.localRotation,19);
   p=elbow.position;
   elbow.rotation=Quaternion.FromToRotation(hand.position-p,w-p)*elbow.rotation;
   elbow.localRotation=Quaternion.RotateTowards(b,elbow.localRotation,26);
   hand.rotation=old;
  }
 }
 public static UpperContactSolver Bind(Rig rig,Dictionary<string,Transform> map){
  var p=rig.P;var spec=p.upperContact;var skin=rig.Skin;
  if(spec==null||!spec.Valid(skin.sharedMesh)||!UpperContactProfile.Ready(skin.sharedMesh)||
    !map.TryGetValue(spec.frame,out var refBone))return null;
  var left=Arm.Bind(p,map,"l");var right=Arm.Bind(p,map,"r");
  if(left==null&&right==null)return null;
  return new UpperContactSolver(spec,skin,refBone,map,new[]{left,right},rig.motion as IArmClearance);
 }
 UpperContactSolver(UpperContactProfile settings,SkinnedMeshRenderer renderer,Transform frame,
   Dictionary<string,Transform> map,Arm[] pair,IArmClearance addon){
  cfg=settings;skin=renderer;spine=frame;guard=addon;arms=pair;unit=cfg.armRadius;
  limit=unit*1.56f;
  if(cfg.sleeve!=null)foreach(var r in cfg.sleeve)limit=Mathf.Max(limit,Mathf.Min(.091f,r));
  var mesh=skin.sharedMesh;var bones=skin.bones;var pose=mesh.bindposes;
  bind=pose[Array.IndexOf(bones,spine)];
  for(int k=0;k<8;k++)shape[k]=mesh.GetBlendShapeIndex(UpperContactProfile.Shape(k));
  for(int i=0;i<2;i++){
   var name=i==0?cfg.left:cfg.right;
   if(string.IsNullOrEmpty(name)||!map.TryGetValue(name,out mount[i]))mount[i]=spine;
   offsets[i]=pose[Array.IndexOf(bones,mount[i])];
  }
 }
 internal float Compression {
  get{
   float value=0;
   for(int i=0;i<pressure.Length;i++)value=Mathf.Max(value,pressure[i]);
   return value;
  }
 }
 public void Clear(){
  foreach(var arm in arms)arm?.Restore();
  if(!written)return;
  if(skin)for(int k=0;k<8;k++)if(shape[k]>=0)skin.SetBlendShapeWeight(shape[k],0);
  written=false;
 }
 public void Reset(){Clear();foreach(var arm in arms)arm?.Forget();Array.Clear(pressure,0,8);}
 Vector3 ePush,wPush;
 static void Project(ref Vector3 sum,Vector3 dir,float amount){
  sum+=dir*Mathf.Max(0,amount-Vector3.Dot(sum,dir));
 }
 void Probe(Vector3 point,float radius,float t,bool record){
  float margin=cfg.radius*1.32f+radius;
  if(point.z<cfg.front-margin||Mathf.Abs(point.y-cfg.height)>margin+cfg.lowerExtension||Mathf.Abs(point.x)>cfg.halfWidth+margin+cfg.sideExtension)return;
  for(int side=0;side<2;side++){
   var rel=point-centers[side];
   float outward=side==0?-1:1;
   float x=rel.x-outward*Mathf.Clamp(outward*rel.x,0,cfg.sideExtension);
   float y=rel.y<0?Mathf.Min(0,rel.y+cfg.lowerExtension)*.835f:rel.y*.90f;
   float z=rel.z;
   float distance=Mathf.Sqrt(x*x+y*y+z*z);
   float edge=Ramp(.40f,.94f,-rel.y/cfg.radius)*Ramp(.30f,1.43f,Mathf.Abs(point.x)/cfg.halfWidth);
   float depth=cfg.radius*(1+.064f*edge)+radius-distance;
   if(depth<=0)continue;
   float contact=Ramp(-.73f,.05f,z/cfg.radius+Mathf.Min(.42f,cfg.sideExtension/cfg.radius));
   if(contact<=0)continue;
   var normal=new Vector3(x*.92f,y*.34f,Mathf.Max(.48f*cfg.radius,z+.14f*cfg.radius)).normalized;
   if(record){
    float h=y/Mathf.Max(.63f*cfg.radius,distance),v=Mathf.Abs(point.x);
    for(int j=0;j<4;j++){
     float dx=((v-cfg.halfWidth)/cfg.radius-((j&1)==0?-.43f:.525f))/1.35f;
     float dy=(h-((j&2)==0?-.39f:.39f))/.95f;
     float influence=Mathf.Exp(-.87f*(dx*dx+dy*dy));
     float value=contact*Mathf.Min(1,depth*1.07f/cfg.depth)*influence;
     int k=side*4+j;demand[k]=Mathf.Max(demand[k],value);
    }
   }
   float compress=shape[0]<0?0:Mathf.Min(.59f*cfg.depth,depth*.56f)*cfg.pressure;
   float push=contact*Mathf.Max(0,depth-compress)*1.04f;
   if(push<=0)continue;
   float factor=1/Mathf.Max(.60f,t*t+(1-t)*(1-t));
   Project(ref ePush,normal,push*(1-t)*factor);
   Project(ref wPush,normal,push*t*factor);
  }
 }
 void Sample(Arm a,Matrix4x4 to,Vector3 e,Vector3 w,bool record){
  ePush=wPush=Vector3.zero;
  for(int n=0;n<=10;n++){
   float t=.1f*n;
   Probe(Vector3.Lerp(e,w,t),cfg.Forearm(t),t,record);
  }
  a.SampleFingers(to);
  if(a.Has(6))Probe(M.Mix(w,a.points[6],.55f),unit*.69f,1,record);
  for(int j=0;j<15;j++){
   if(!a.Has(j))continue;
   var f=a.points[j];
   Probe(f,unit*(j%3==0?.345f:.265f),1,record);
   if(j%3==2&&a.Has(j-1))Probe(M.Add(f,M.Mul(M.Sub(f,a.points[j-1]),.76f)),unit*.207f,1,record);
  }
 }
 public void Solve(float dt,bool reset,float dance){
  var accessory=guard;
  var from=spine.localToWorldMatrix*bind;var to=from.inverse;
  accessory?.Frame(to);
  Array.Clear(demand,0,8);
  for(int i=0;i<2;i++){
   Vector3 rest=cfg.Center(i);
   var anchor=(to*mount[i].localToWorldMatrix*offsets[i]).MultiplyPoint3x4(rest);
   centers[i]=Vector3.Lerp(rest,anchor,cfg.follow);
  }
  foreach(var arm in arms){
   if(arm==null)continue;
   float gain=cfg.correction*Mathf.Clamp01(dance);
   Vector3 origin=to.MultiplyPoint3x4(arm.hand.position);
   Vector3 startElbow=to.MultiplyPoint3x4(arm.elbow.position);
   for(int pass=0;pass<4;pass++){
    var elbow=pass==0?startElbow:M.Point(to,arm.elbow.position);
    var wrist=pass==0?origin:M.Point(to,arm.hand.position);
    Sample(arm,to,elbow,wrist,pass==0);
    if(accessory!=null&&gain>0&&accessory.Clearance>0){
     Vector3 avoid=Vector3.zero;
     accessory.Guard(wrist,unit*.64f,ref avoid);
     if(arm.Has(6))accessory.Guard((wrist+arm.points[6])*.5f,unit*.71f,ref avoid);
     if((wrist-centers[1]).sqrMagnitude<unit*unit*128){
      for(int finger=0;finger<15;finger++){
       if(!arm.Has(finger))continue;
       var point=arm.points[finger];
       accessory.Guard(point,unit*.32f,ref avoid);
       if(finger%3==2&&arm.Has(finger-1))accessory.Guard(point+(point-arm.points[finger-1])*.85f,unit*.276f,ref avoid);
      }
     }
     wPush+=avoid*accessory.Clearance;ePush+=avoid*(.55f*accessory.Clearance);
    }
    if(gain<=0||ePush.sqrMagnitude+wPush.sqrMagnitude<1e-7f)break;
    if(pass==0)arm.Begin();
    // Allow longitudinal wrist corrections to flex the elbow instead of
    // forcing the wrist through the lower edge of the garment.
    var axis=(wrist-elbow).normalized;
    var along=Vector3.Dot(wPush,axis)*axis;
    var a=elbow+Vector3.ClampMagnitude(ePush+.68f*along,unit)*gain;
    var b=origin+Vector3.ClampMagnitude(wrist-origin+Vector3.ClampMagnitude(wPush,unit)*gain,limit);
    arm.Fit(from.MultiplyPoint3x4(a),from.MultiplyPoint3x4(b));
   }
   arm.Finish(to,startElbow,origin,dt,reset,gain);
  }
  for(int k=0;k<8;k++){
   float old=pressure[k],target=demand[k]*cfg.pressure;
   float t=reset||cfg.pressure==0?1:dt==0?0:1-Mathf.Exp(-dt*(target>old?123*cfg.response:25*cfg.recovery));
   float value=pressure[k]=Mathf.Lerp(old,target,t);
   if(value<.0001f||shape[k]<0)continue;
   skin.SetBlendShapeWeight(shape[k],value*100);written=true;
  }
 }
}
}
