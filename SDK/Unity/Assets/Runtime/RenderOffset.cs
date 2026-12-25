using UnityEngine;

namespace CharacterBridge {
// The outermost camera owns the temporary visual transform. The original
// local scale may be non-uniform and the item pivot need not be at the hand.
public sealed class RenderOffset {
 Camera owner;
 HeldVisuals hidden;
 public static bool PreviewDance(bool preview,int requested,int playing,float elapsed,int bones,bool wasHidden){
  if(!preview||requested<=0||bones==0)return false;
  // Keep the prop out of the transition between two body clips.
  return elapsed<0?wasHidden:playing==requested;
 }
 // The visual belongs to this camera only. Leave the scene hierarchy,
 // animator and pooled object active, restoring each renderer after drawing.
 public void Hide(Camera cam,Transform item){
  if(owner||!cam||!item||cam.transform.IsChildOf(item))return;
  owner=cam;
  if(hidden==null)hidden=new HeldVisuals();
  hidden.Set(item.gameObject);
 }
 Transform target,parent;
 Vector3 original,applied,originalScale,appliedScale;
 Quaternion originalRotation,appliedRotation;
 bool rotated;
 public void Apply(Camera cam,Transform item,Vector3 delta)=>Apply(cam,item,delta,Vector3.zero,1);
 public void Apply(Camera cam,Transform item,Vector3 delta,Vector3 pivot,float scale){
  ApplyCore(cam,item,delta,pivot,default,false,scale);
 }
 public void Apply(Camera cam,Transform item,Vector3 delta,Quaternion rotation,float scale){
  Apply(cam,item,delta,Vector3.zero,rotation,scale);
 }
 public void Apply(Camera cam,Transform item,Vector3 delta,Vector3 pivot,Quaternion rotation,float scale){
  ApplyCore(cam,item,delta,pivot,rotation,true,scale);
 }
 // Resolve the contact after both scale and rotation, in the actual parent
 // space. Rotating around the controller origin otherwise sweeps a nonzero
 // lever arm even if the unrotated offset matched the palm exactly.
 internal void ApplyGrip(Camera cam,Transform item,Vector3 localGrip,Vector3 palm,Quaternion rotation,float scale){
  ApplyCore(cam,item,palm,localGrip,rotation,true,scale,true);
 }
 void ApplyCore(Camera cam,Transform item,Vector3 delta,Vector3 pivot,Quaternion rotation,bool applyRotation,float scale,bool anchored=false){
  if(owner||!cam||!item||!(scale>0&&scale<=1)||
     (delta.sqrMagnitude<1e-10f&&scale==1&&!applyRotation))return;
  owner=cam;target=item;parent=item.parent;
  original=item.localPosition;originalScale=item.localScale;originalRotation=item.localRotation;rotated=applyRotation;
  var position=item.position;
  if(scale!=1)item.localScale=originalScale*scale;
  if(applyRotation)item.rotation=rotation;
  item.position=anchored?position+(delta-item.TransformPoint(pivot)):position+delta+(position-pivot)*(scale-1);
  applied=item.localPosition;appliedScale=item.localScale;
  appliedRotation=item.localRotation;
 }
 public void After(Camera cam){if(owner==cam)Restore();}
 public void Restore(){
  hidden?.Restore();
  if(target){
   if(target.parent==parent&&target.localPosition.Equals(applied))target.localPosition=original;
   if(!originalScale.Equals(appliedScale)&&target.localScale.Equals(appliedScale))target.localScale=originalScale;
   if(rotated&&target.parent==parent&&target.localRotation.Equals(appliedRotation))target.localRotation=originalRotation;
  }
  target=null;parent=null;owner=null;rotated=false;
 }
}
}
