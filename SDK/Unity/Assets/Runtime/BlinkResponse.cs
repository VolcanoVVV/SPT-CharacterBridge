using UnityEngine;

namespace com.volcano.characterbridge {
// Sample the final lids once per actor, after expression tracks and before
// camera gaze. Restore the exact underlying pose before the next sample.
internal sealed class BlinkResponse {
 readonly Transform head,left,right;
 readonly Vector3 localAxis;
 readonly SkinnedMeshRenderer skin;
 readonly int lidL,lidR;
 Quaternion baseL,baseR;
 bool applied,armed;
 float elapsed=1,last;
 public BlinkResponse(SkinnedMeshRenderer renderer,Transform headBone,Transform l,Transform r,Vector3 axis){
  skin=renderer;head=headBone;left=l;right=r;localAxis=axis;
  lidL=skin.sharedMesh.GetBlendShapeIndex("L_blink_pose");
  lidR=skin.sharedMesh.GetBlendShapeIndex("R_blink_pose");
 }
 public void Restore(){
  if(!applied)return;
  if(left)left.localRotation=baseL;
  if(right)right.localRotation=baseR;
  applied=false;
 }
 public void Reset(){Restore();armed=false;last=0;elapsed=1;}
 public void Step(float dt,float gain){
  Restore();
  if(gain<=0||dt>.12f||!head||!left||!right||!skin||lidL<0||lidR<0){Reset();return;}
  float lid=Mathf.Min(skin.GetBlendShapeWeight(lidL),skin.GetBlendShapeWeight(lidR))*.01f;
  if(lid>.68f){armed=true;elapsed=1;}
  if(armed&&lid<.32f){
   // Interpolate the opening edge so the phase does not depend on frame rate.
   elapsed=dt*Mathf.Clamp01((.32f-lid)/Mathf.Max(.001f,last-lid));armed=false;
  }else elapsed=Mathf.Min(1,elapsed+Mathf.Max(0,dt));
  last=lid;
  if(elapsed>=.26f||lid>.48f)return;
  float angle=.92f*gain*Mathf.Exp(-17f*elapsed)*Mathf.Sin(43f*elapsed);
  var turn=Quaternion.AngleAxis(angle,head.rotation*localAxis);
  baseL=left.localRotation;baseR=right.localRotation;applied=true;
  left.rotation=turn*left.rotation;right.rotation=turn*right.rotation;
 }
}
}
