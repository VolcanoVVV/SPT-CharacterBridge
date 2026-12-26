using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// EFT can collect visibility before LateUpdate, when the FPS camera has been
// restored. Retain only the last rendered frustum for that intervening tick.
// Derive planes from the rendered pose, independent of a stale FPS override.
public sealed class OrbitFrustum {
 readonly Plane[] planes=new Plane[6];
 int stamp;
 Camera owner;
 public Vector3 Position {get;private set;}
 public void Clear()=>owner=null;
 public Plane[] Read(Camera camera,int frame){
  return camera&&camera==owner&&unchecked((uint)(frame-stamp))<=1?planes:null;
 }
 public void Capture(Camera camera,int frame){
  Clear();
  var m=camera.projectionMatrix*camera.worldToCameraMatrix;
  var w=m.GetRow(3);
  for(int i=0;i<6;i++){
   var v=w+m.GetRow(i/2)*((i&1)==0?1f:-1f);
   var n=new Vector3(v.x,v.y,v.z);
   var length=n.magnitude;
   if(!(length>1e-8f)||float.IsInfinity(length)||float.IsNaN(v.w)||float.IsInfinity(v.w))return;
   planes[i]=new Plane(n/length,v.w/length);
  }
  Position=camera.transform.position;stamp=frame;owner=camera;
 }
}

// The controller's eye can be a separate transform. Borrow only that leaf,
// never a camera ancestor, and yield to a new parent or animation owner.
internal sealed class OrbitEye {
 Transform target,parent;
 Vector3 prior,applied;
 Quaternion priorRotation,appliedRotation;
 internal bool Apply(Transform eye,Camera camera){
  Restore();
  if(!eye||!camera||camera.transform.IsChildOf(eye))return false;
  target=eye;parent=eye.parent;
  prior=eye.localPosition;priorRotation=eye.localRotation;
  eye.SetPositionAndRotation(camera.transform.position,camera.transform.rotation);
  applied=eye.localPosition;appliedRotation=eye.localRotation;
  return true;
 }
 internal void Restore(){
  var eye=target;target=null;
  if(!eye||eye.parent!=parent)return;
  if(eye.localPosition==applied)eye.localPosition=prior;
  if(eye.localRotation==appliedRotation)eye.localRotation=priorRotation;
 }
}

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
 Vector3 worldPosition;
 Quaternion worldRotation;
 Matrix4x4 priorMatrix,priorView;
 bool priorOcclusion,customMatrix,customView,visibilityOwned;
 internal Vector3 NativePosition {get;private set;}
 void BeginVisibility(Camera camera){
  NativePosition=camera.transform.position;
  priorOcclusion=camera.useOcclusionCulling;
  priorMatrix=camera.cullingMatrix;
  camera.ResetCullingMatrix();
  customMatrix=!camera.cullingMatrix.Equals(priorMatrix);
  priorView=camera.worldToCameraMatrix;
  camera.ResetWorldToCameraMatrix();
  customView=!camera.worldToCameraMatrix.Equals(priorView);
  visibilityOwned=true;
 }
 // Let Unity derive the frustum from the orbit, including any later FOV
 // adjustments. The baked first-person occlusion cells are not authoritative
 // for a reverse shot from the other side of the player.
 static void RefreshVisibility(Camera camera){
  camera.useOcclusionCulling=false;
  // An explicit view survives Transform changes and ResetCullingMatrix.
  // Derive both matrices from the same final orbit pose, in that order.
  camera.ResetWorldToCameraMatrix();
  camera.ResetCullingMatrix();
 }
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
   if(tr.position!=worldPosition||tr.rotation!=worldRotation){
    tr.SetPositionAndRotation(worldPosition,worldRotation);
    appliedPosition=tr.localPosition;appliedRotation=tr.localRotation;
   }
   RefreshVisibility(cam);
   return true;
  }
  Render(cam,pivot,mask,dt,weight,stature);
  parent=cam.transform.parent;
  appliedPosition=cam.transform.localPosition;appliedRotation=cam.transform.localRotation;
  worldPosition=cam.transform.position;worldRotation=cam.transform.rotation;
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
    Vector3 to,Quaternion end,float weight,int mask,float? turn=null)=>ViewTransition.Blend(cam,pivot,from,begin,to,end,weight,mask,turn);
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
  BeginVisibility(camera);
  // Keep the same side of the arc when the user looks across 180 degrees
  // during the transition. A shortest-path slerp would flip sides mid-frame.
  if(weight>=1)yawSpan=null;
  else{
   float offset=Mathf.DeltaAngle(Heading(tr.rotation),yaw);
   yawSpan=yawSpan.HasValue?yawSpan.Value+Mathf.DeltaAngle(yawSpan.Value,offset):offset;
  }
  Blend(camera,pivot,tr.position,tr.rotation,pivot+back*distance,rot,weight,mask,yawSpan);
  RefreshVisibility(camera);
 }
 public void After(Camera cam){if(!staged&&cam==saved)Restore();}
 public void Restore(){
  var cam=saved;saved=null;
  var originalParent=parent;parent=null;
  bool owned=staged;staged=false;
  if(visibilityOwned){
   visibilityOwned=false;
   if(cam){
    if(!cam.useOcclusionCulling)cam.useOcclusionCulling=priorOcclusion;
    // Respect a new explicit matrix supplied after our last render.
    var current=cam.cullingMatrix;
    cam.ResetCullingMatrix();
    if(!current.Equals(cam.cullingMatrix))cam.cullingMatrix=current;
    else if(customMatrix)cam.cullingMatrix=priorMatrix;
    var view=cam.worldToCameraMatrix;
    cam.ResetWorldToCameraMatrix();
    if(!view.Equals(cam.worldToCameraMatrix))cam.worldToCameraMatrix=view;
    else if(customView)cam.worldToCameraMatrix=priorView;
   }
  }
  if(!cam)return;
  var tr=cam.transform;
  if(owned&&tr.parent!=originalParent)return;
  // An unrelated camera owner may have taken over after rendering.
  if(!owned||tr.localPosition==appliedPosition)tr.localPosition=position;
  if(!owned||tr.localRotation==appliedRotation)tr.localRotation=rotation;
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
