using UnityEngine;
using M=CharacterBridge.MotionMath;

namespace CharacterBridge {
// World-oriented vectors in metres. Keep the common translation out of
// small offsets even if a preview rig sits far from the scene origin.
public static class MotionSpace {
 public static Vector3 Offset(Transform root,Transform bone){
  if(bone==root)return default;
  var v=bone.localPosition;
  var p=bone.parent;
  while(p&&p!=root){
   v=M.Add(p.localPosition,M.Rotate(p.localRotation,M.Scale(v,p.localScale)));
   p=p.parent;
  }
  return p?root.TransformVector(v):M.Sub(bone.position,root.position);
 }

 // RotateTowards snaps to its input when two directions are almost
 // parallel. Inside the cone, project directly onto the length sphere.
 public static Vector3 Bend(Vector3 axis,Vector3 tip,float radians)=>Bend(axis,tip,radians,Mathf.Cos(radians));
 internal static Vector3 Bend(Vector3 axis,Vector3 tip,float radians,float cos){
  float a=M.Dot(axis,axis),b=M.Dot(tip,tip);
  if(b<=1e-12f)return axis;
  if(M.Dot(axis,tip)>=cos*System.MathF.Sqrt(a*b))
   return M.Mul(tip,System.MathF.Sqrt(a/b));
  return Vector3.RotateTowards(axis,tip,radians,0);
 }

 // A near-parallel dot can round to 1 well before the corresponding
 // displacement is sub-pixel. Retain the sine term in the cross product.
 public static Quaternion Swing(Vector3 a,Vector3 b){
  var dot=M.Dot(a,b);
  if(dot<0)return Quaternion.FromToRotation(a,b);
  var cross=M.Cross(a,b);
  float w=System.MathF.Sqrt(M.Dot(a,a)*M.Dot(b,b))+dot;
  Quaternion result=default;
  if(w<1e-12f){result.w=1;return result;}
  float inv=1/System.MathF.Sqrt(M.Dot(cross,cross)+w*w);
  result.x=cross.x*inv;result.y=cross.y*inv;result.z=cross.z*inv;result.w=w*inv;
  return result;
 }
}
}
