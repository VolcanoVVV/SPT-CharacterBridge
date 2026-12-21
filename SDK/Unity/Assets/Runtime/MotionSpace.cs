using UnityEngine;

namespace com.volcano.characterbridge {
// World-oriented vectors in metres. Keep the common translation out of
// small offsets even if a preview rig sits far from the scene origin.
public static class MotionSpace {
 public static Vector3 Offset(Transform root,Transform bone){
  if(bone==root)return Vector3.zero;
  var v=bone.localPosition;
  var p=bone.parent;
  while(p&&p!=root){
   v=p.localPosition+p.localRotation*Vector3.Scale(v,p.localScale);
   p=p.parent;
  }
  return p?root.TransformVector(v):bone.position-root.position;
 }

 // RotateTowards snaps to its input when two directions are almost
 // parallel. Inside the cone, project directly onto the length sphere.
 public static Vector3 Bend(Vector3 axis,Vector3 tip,float radians){
  float a=axis.sqrMagnitude,b=tip.sqrMagnitude;
  if(b<=1e-12f)return axis;
  if(Vector3.Dot(axis,tip)>=Mathf.Cos(radians)*Mathf.Sqrt(a*b))
   return tip*Mathf.Sqrt(a/b);
  return Vector3.RotateTowards(axis,tip,radians,0);
 }

 // A near-parallel dot can round to 1 well before the corresponding
 // displacement is sub-pixel. Retain the sine term in the cross product.
 public static Quaternion Swing(Vector3 a,Vector3 b){
  var dot=Vector3.Dot(a,b);
  if(dot<0)return Quaternion.FromToRotation(a,b);
  var cross=Vector3.Cross(a,b);
  float w=Mathf.Sqrt(a.sqrMagnitude*b.sqrMagnitude)+dot;
  if(w<1e-12f)return Quaternion.identity;
  float inv=1/Mathf.Sqrt(cross.sqrMagnitude+w*w);
  return new Quaternion(cross.x*inv,cross.y*inv,cross.z*inv,w*inv);
 }
}
}
