using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Orbit applies only while rendering the local gameplay camera. Never reparent it.
public sealed class DanceOrbit {
 public float yaw {get;private set;}
 public float pitch {get;private set;}
 float distance,zoom=1,targetZoom=1;
 Vector2 pan;
 float? yawSpan;
 public void Zoom(float wheel){
  if(float.IsNaN(wheel)||float.IsInfinity(wheel))return;
  targetZoom=Mathf.Clamp(targetZoom*Mathf.Exp(-.155f*wheel),.23f,2.8f);
 }
 public void Pan(float x,float y){
  if(float.IsNaN(x+y)||float.IsInfinity(x+y))return;
  // Drag the subject in screen space, compensating for the orbit radius.
  float step=Mathf.Clamp(distance,.65f,6)*Mathf.Deg2Rad;
  pan.x=Mathf.Clamp(pan.x-x*step,-1.35f,1.35f);
  pan.y=Mathf.Clamp(pan.y-y*step,-.85f,1.35f);
 }
 Camera saved;
 Vector3 position;
 Quaternion rotation;
 // A staged orbit spans the whole render frame, including camera effects
 // which sample before our pre-cull hook or after Camera.onPostRender.
 bool staged;
 Transform parent;
 Vector3 appliedPosition;
 Quaternion appliedRotation;
 internal bool Stage(Camera cam,Vector3 pivot,int mask,float dt,float weight,float stature){
  if(!cam)return false;
  if(staged&&saved==cam){
   // A later camera controller may have supplied a newer native pose.
   // Reuse the orbit without stepping zoom or collision recovery twice.
   var tr=cam.transform;
   if(tr.parent!=parent){Restore();return false;}
   bool moved=tr.localPosition!=appliedPosition;
   bool turned=tr.localRotation!=appliedRotation;
   if(moved)position=tr.localPosition;
   if(turned)rotation=tr.localRotation;
   if(moved||turned)tr.SetLocalPositionAndRotation(appliedPosition,appliedRotation);
   return true;
  }
  Render(cam,pivot,mask,dt,weight,stature);
  parent=cam.transform.parent;
  appliedPosition=cam.transform.localPosition;appliedRotation=cam.transform.localRotation;
  staged=true;
  return true;
 }
 // Ignore pitch/roll. At a vertical view the projected right vector is stable.
 public static float Heading(Quaternion view){
  var forward=view*Vector3.forward;
  if(forward.x*forward.x+forward.z*forward.z<.000001f){
   var right=view*Vector3.right;
   forward=new Vector3(-right.z,0,right.x);
  }
  return Mathf.Repeat(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,360f);
 }
 public void Start(float facing){
  Restore();yawSpan=null;yaw=Mathf.Repeat(facing+180,360);pitch=6;distance=0;zoom=targetZoom=1;pan=Vector2.zero;
 }
 public void Look(float x,float y){
  if(float.IsNaN(x+y)||float.IsInfinity(x+y))return;
  yaw=Mathf.Repeat(yaw+x,360);pitch=Mathf.Clamp(pitch-y,-36,65);
 }
 public static float Progress(float current,bool entering,float dt,float duration){
  if(duration<=0)return entering?1:0;
  return Mathf.MoveTowards(current,entering?1:0,Mathf.Max(0,dt)/duration);
 }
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
 public void Render(Camera camera,Vector3 pivot,int mask,float dt,float weight=1)=>Render(camera,pivot,mask,dt,weight,1f);
 public void Render(Camera camera,Vector3 pivot,int mask,float dt,float weight,float stature){
  Restore();
  float fov=Mathf.Clamp(camera.fieldOfView,20,100);
  float radius=Mathf.Max(.14f,camera.nearClipPlane*1.15f);
  float aim=Mathf.Clamp(1.23f/Mathf.Tan(fov*Mathf.Deg2Rad*.5f),1.7f,6.9f)*(BodySize.Supported(stature)?stature:1f);
  var rot=Quaternion.Euler(pitch,yaw,0);
  zoom=Mathf.Lerp(zoom,targetZoom,1-Mathf.Exp(-16*Mathf.Max(0,dt)));
  aim=Mathf.Clamp(aim*zoom,.65f,9f);
  var shift=rot*new Vector3(pan.x,pan.y,0);
  float length=shift.magnitude;
  if(length>.0001f&&Physics.SphereCast(pivot,radius,shift/length,out var blocker,length,mask,QueryTriggerInteraction.Ignore))
   shift*=Mathf.Max(0,blocker.distance-.06f)/length;
  pivot+=shift;
  var back=rot*Vector3.back;
  if(Physics.SphereCast(pivot,radius,back,out var hit,aim,mask,QueryTriggerInteraction.Ignore))
   aim=Mathf.Max(.04f,hit.distance-.06f);
  distance=distance<=0||aim<distance?aim:Mathf.MoveTowards(distance,aim,Mathf.Max(0,dt)*5);
  var tr=camera.transform;position=tr.localPosition;rotation=tr.localRotation;saved=camera;
  // Keep the same side of the arc when the user looks across 180 degrees
  // during the transition. A shortest-path slerp would flip sides mid-frame.
  if(weight>=1)yawSpan=null;
  else{
   float offset=Mathf.DeltaAngle(Heading(tr.rotation),yaw);
   yawSpan=yawSpan.HasValue?yawSpan.Value+Mathf.DeltaAngle(yawSpan.Value,offset):offset;
  }
  Blend(camera,pivot,tr.position,tr.rotation,pivot+back*distance,rot,weight,mask,yawSpan);
 }
 public void After(Camera cam){if(!staged&&cam==saved)Restore();}
 public void Restore(){
  var cam=saved;saved=null;
  var originalParent=parent;parent=null;
  bool owned=staged;staged=false;
  if(!cam)return;
  var tr=cam.transform;
  if(owned&&tr.parent!=originalParent)return;
  // An unrelated camera owner may have taken over after rendering.
  if(!owned||tr.localPosition==appliedPosition)tr.localPosition=position;
  if(!owned||tr.localRotation==appliedRotation)tr.localRotation=rotation;
 }
}

// Visual-only stow. Snapshot each renderer once, including ones already hidden by other mods.
public sealed class HeldVisuals {
 GameObject root;
 readonly List<Renderer> items=new List<Renderer>();
 readonly List<bool> hidden=new List<bool>();
 readonly List<Renderer> scan=new List<Renderer>();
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

// Render first-person body pieces as third-person pieces without changing the
// shared EFT/HollywoodCam POV enum. The clone uses the same mode as the legs.
public sealed class DanceBody {
 readonly List<(Renderer renderer,UnityEngine.Rendering.ShadowCastingMode mode,bool hidden,bool hands)> saved
  =new List<(Renderer,UnityEngine.Rendering.ShadowCastingMode,bool,bool)>();
 public void Show(Renderer r,bool hands){
  if(!r)return;
  saved.Add((r,r.shadowCastingMode,r.forceRenderingOff,hands));
  if(hands)r.forceRenderingOff=true;
  else if(r.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
   r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On;
 }
 public void Restore(){
  for(int i=saved.Count-1;i>=0;i--){
   var item=saved[i];var r=item.renderer;
   if(!r)continue;
   if(item.hands)r.forceRenderingOff=item.hidden;
   else if(r.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On)r.shadowCastingMode=item.mode;
  }
  saved.Clear();
 }
}

}
