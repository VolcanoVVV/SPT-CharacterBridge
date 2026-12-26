using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace CharacterBridge {
// In the 5.0 interop assembly even Vector3 operators invoke the native player.
// Keep these inner loops on value fields, including construction and comparisons.
// Keep the original operation order so the Unity reference can check every result.
internal static class MotionMath {
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Vector3 Add(Vector3 a, Vector3 b) {
  a.x+=b.x; a.y+=b.y; a.z+=b.z;
  return a;
 }
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Vector3 Sub(Vector3 a, Vector3 b) {
  a.x-=b.x; a.y-=b.y; a.z-=b.z;
  return a;
 }
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Vector3 Mul(Vector3 v, float k) {
  v.x*=k; v.y*=k; v.z*=k;
  return v;
 }
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static float Dot(Vector3 a, Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Vector3 Point(in Matrix4x4 m,Vector3 p){
  Vector3 v=default;
  v.x=m.m00*p.x+m.m01*p.y+m.m02*p.z+m.m03;
  v.y=m.m10*p.x+m.m11*p.y+m.m12*p.z+m.m13;
  v.z=m.m20*p.x+m.m21*p.y+m.m22*p.z+m.m23;
  return v;
 }
 internal static Vector3 Limit(Vector3 v, float max) {
  float sq=Dot(v,v);
  if(sq>max*max) {
   float length=MathF.Sqrt(sq);
   v.x/=length; v.y/=length; v.z/=length;
   v=Mul(v,max);
  }
  return v;
 }
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Vector3 Divide(Vector3 v,float k){
  v.x/=k;v.y/=k;v.z/=k;
  return v;
 }
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Vector3 Mix(Vector3 a,Vector3 b,float weight)=>Add(a,Mul(Sub(b,a),weight));

 internal static Vector3 Scale(Vector3 a,Vector3 b){
  a.x*=b.x;a.y*=b.y;a.z*=b.z;
  return a;
 }
 internal static Vector3 Cross(Vector3 a,Vector3 b){
  Vector3 c=default;
  c.x=a.y*b.z-a.z*b.y;c.y=a.z*b.x-a.x*b.z;c.z=a.x*b.y-a.y*b.x;
  return c;
 }

 // Keep the individual float products in Unity's order. In particular,
 // precomposing bind and alignment rotations changes the bent fingertip.
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Quaternion Compose(Quaternion a,Quaternion b){
  Quaternion q=default;
  q.x=a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y;
  q.y=a.w*b.y+a.y*b.w+a.z*b.x-a.x*b.z;
  q.z=a.w*b.z+a.z*b.w+a.x*b.y-a.y*b.x;
  q.w=a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z;
  return q;
 }
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static Vector3 Rotate(Quaternion q,Vector3 v){
  float x=q.x*2,y=q.y*2,z=q.z*2;
  float xx=q.x*x,yy=q.y*y,zz=q.z*z,xy=q.x*y,xz=q.x*z,yz=q.y*z;
  float wx=q.w*x,wy=q.w*y,wz=q.w*z;
  Vector3 r=default;
  r.x=(1-(yy+zz))*v.x+(xy-wz)*v.y+(xz+wy)*v.z;
  r.y=(xy+wz)*v.x+(1-(xx+zz))*v.y+(yz-wx)*v.z;
  r.z=(xz-wy)*v.x+(yz+wx)*v.y+(1-(xx+yy))*v.z;
  return r;
 }
 internal static Vector3 Place(Vector3 pivot,Quaternion rotation,Vector3 offset,float scale)=>
  Add(pivot,Rotate(rotation,Mul(offset,scale)));
 internal static Vector3 Origin(Vector3 point,Quaternion rotation,Vector3 offset,float scale)=>
  Sub(point,Rotate(rotation,Mul(offset,scale)));

 internal static void Bend(Quaternion relative,out Vector3 axis,out float sin2){
  axis=default;
  axis.x=relative.x;axis.y=relative.y;axis.z=relative.z;
  sin2=Math.Min(1f,Dot(axis,axis));
  if(sin2<=1e-8f){axis=default;return;}
  float length=MathF.Sqrt(sin2);
  axis.x/=length;axis.y/=length;axis.z/=length;
 }

 // Probe once per finger. All four cuff directions use the same local
 // point and axial contact, only the radial gap depends on direction.
 [MethodImpl(MethodImplOptions.AggressiveInlining)]
 internal static float Unit(float v)=>v<0?0:v>1?1:v;
 static float Ramp(float a,float b,float value)=>Unit((value-a)/(b-a));
 internal static Vector3 Probe(Quaternion inv,Vector3 tip,Vector3 wrist,float scale,Vector3 axis,out float contact){
  var q=Rotate(inv,Sub(tip,wrist));
  q.x/=scale;q.y/=scale;q.z/=scale;
  float u=Dot(q,axis);
  contact=Ramp(.065f,.032f,u)*Ramp(-.085f,-.025f,u);
  return q;
 }
 internal static float Pressure(Vector3 point,Vector3 direction,float clearance,float contact)=>
  contact*Unit((Dot(point,direction)-clearance)/.022f);

 internal static bool Knuckle(ref Vector3 current, Vector3 original, Vector3 offset,
                               Vector3 axis, float sin2, float blend, float limit) {
  var radial=Sub(offset,Mul(axis,Dot(offset,axis)));
  // Bound very tight folds. Never invert the near-singular 180-degree case.
  float gain=1/MathF.Sqrt(Math.Max(.36f,1-blend*sin2))-1;
  var point=Add(original,Limit(Mul(radial,gain),limit));
  var diff=Sub(point,current);
  if(Dot(diff,diff)<=1e-12f)return false;
  current=point;
  return true;
 }

 internal static void Push(ref Vector3 p, Vector3 a, Vector3 b, float radius) {
  var dir=Sub(b,a);
  float u=Dot(Sub(p,a),dir)/Math.Max(.00001f,Dot(dir,dir));
  var line=Add(a,Mul(dir,u<0?0:u>1?1:u));
  var d=Sub(p,line);
  float q=Dot(d,d);
  if(q<radius*radius&&q>1e-9f)p=Add(line,Mul(d,radius/MathF.Sqrt(q)));
 }

 internal static Vector3 Drive(Vector3 move, Vector3 travel, float carry, float dt)=>
  Limit(Sub(move,Mul(travel,carry)),dt*.75f);

 // Analytic spring step. Both outputs depend on the incoming velocity.
 internal static Vector3 Spring(ref Vector3 velocity, Vector3 offset, Vector3 target,
                                Vector3 drag, Vector3 drive, float inertia,
                                float decay, float c, float d, float s, float k) {
  var err=Sub(Sub(Sub(offset,target),drag),Mul(drive,inertia));
  var delta=Mul(Add(Mul(err,c+d*s),Mul(velocity,s)),decay);
  velocity=Mul(Sub(Mul(velocity,c-d*s),Mul(err,k*k*s)),decay);
  return delta;
 }
}
}
