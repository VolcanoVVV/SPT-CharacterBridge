using System.Collections.Generic;
using UnityEngine;

#if CB_IL2CPP
using RendererBuffer = Il2CppSystem.Collections.Generic.List<UnityEngine.Renderer>;
#else
using RendererBuffer = System.Collections.Generic.List<UnityEngine.Renderer>;
#endif
namespace CharacterBridge {
// Render-only change of native POV, relative to the moving actor.
public sealed class ViewTransition {
 public static void Blend(Camera cam,Vector3 pivot,Vector3 from,Quaternion begin,
    Vector3 to,Quaternion end,float weight,int mask,float? turn=null){
  float t=Mathf.SmoothStep(0,1,weight);
  if(t<=0){cam.transform.SetPositionAndRotation(from,begin);return;}
  if(t>=1){cam.transform.SetPositionAndRotation(to,end);return;}
  // Interpolate the aim point and orbit radius. A straight line between
  // opposing third-person views would travel through the character.
  var f=begin*Vector3.forward;var g=end*Vector3.forward;
  float a=Mathf.Max(0,Vector3.Dot(pivot-from,f)),b=Mathf.Max(0,Vector3.Dot(pivot-to,g));
  var q=Quaternion.Slerp(begin,end,t);
  if(turn.HasValue){
   var undo=Quaternion.AngleAxis(-turn.Value,Vector3.up);
   q=Quaternion.AngleAxis(turn.Value*t,Vector3.up)*Quaternion.Slerp(begin,undo*end,t);
  }
  var pos=Vector3.Lerp(from+f*a,to+g*b,t)-q*Vector3.forward*Mathf.Lerp(a,b,t);
  var path=pos-pivot;float length=path.magnitude;
  if(mask!=0&&length>.001f&&Physics.SphereCast(pivot,Mathf.Max(.1f,cam.nearClipPlane),path/length,out var hit,length,mask,QueryTriggerInteraction.Ignore))
   pos=pivot+path*(Mathf.Max(.025f,hit.distance-.04f)/length);
  cam.transform.SetPositionAndRotation(pos,q);
 }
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
   Blend(camera,pivot,pivot+from,rotation,tr.position,tr.rotation,(time-start)/duration,mask);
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
// Visual-only stow. Snapshot each renderer once, including ones already hidden by other mods.
public sealed class HeldVisuals {
 GameObject root;
 readonly RendererBuffer items=new RendererBuffer();
 readonly List<bool> hidden=new List<bool>();
 readonly RendererBuffer scan=new RendererBuffer();
 // Menu and world actors can repopulate their held visual under the same root.
 // Reapply without losing pre-existing per-renderer visibility.
 public void Refresh(GameObject target){
  if(!target||root!=target){Set(target);return;}
  target.GetComponentsInChildren<Renderer>(true,scan);
  for(int i=items.Count-1;i>=0;i--){
   var r=items[i];
   if(r&&r.transform.IsChildOf(target.transform)){r.forceRenderingOff=true;continue;}
   if(r)r.forceRenderingOff=hidden[i];
   items.RemoveAt(i);hidden.RemoveAt(i);
  }
  for(int i=0;i<scan.Count;i++){
   var r=scan[i];
   if(!r||(i<items.Count&&items[i]==r)||items.Contains(r))continue;
   items.Add(r);hidden.Add(r.forceRenderingOff);r.forceRenderingOff=true;
  }
  scan.Clear();
 }
 public void Set(GameObject target){
  if(!target){Restore();return;}
  if(root==target)return;
  Restore();root=target;target.GetComponentsInChildren<Renderer>(true,items);
  foreach(var r in items)hidden.Add(r&&r.forceRenderingOff);
  foreach(var r in items)if(r)r.forceRenderingOff=true;
 }
 public void Restore(){
  if(!ReferenceEquals(root,null)){
   for(int i=0;i<hidden.Count;i++)if(items[i])items[i].forceRenderingOff=hidden[i];
   root=null;items.Clear();hidden.Clear();
  }
 }
}
}
