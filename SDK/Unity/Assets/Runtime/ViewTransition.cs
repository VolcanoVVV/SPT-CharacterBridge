using UnityEngine;

namespace com.volcano.characterbridge {
// Render-only change of native POV, relative to the moving actor.
public sealed class ViewTransition {
 Camera tracked,saved;
 Vector3 last,from,local,anchor;
 Quaternion lastRotation,rotation,localRotation;
 float start,seen;
 bool blending;
 public void Render(Camera camera,Vector3 pivot,int mask,float time,float duration,bool changed){
  Restore();
  var tr=camera.transform;
  if(tracked!=camera||time-seen>.2f||(pivot-anchor).sqrMagnitude>1f||duration<=0){
   tracked=camera;blending=false;
  }else if(changed){
   from=last;rotation=lastRotation;start=time;blending=true;
  }
  if(blending&&time-start<duration){
   saved=camera;local=tr.localPosition;localRotation=tr.localRotation;
   DanceOrbit.Blend(camera,pivot,pivot+from,rotation,tr.position,tr.rotation,(time-start)/duration,mask);
  }else blending=false;
  last=tr.position-pivot;lastRotation=tr.rotation;anchor=pivot;seen=time;
 }
 public void After(Camera cam){if(cam==saved)Restore();}
 public void Restore(){
  var cam=saved;saved=null;
  if(cam)cam.transform.SetLocalPositionAndRotation(local,localRotation);
 }
 public void Reset(){Restore();tracked=null;blending=false;}
}
}
