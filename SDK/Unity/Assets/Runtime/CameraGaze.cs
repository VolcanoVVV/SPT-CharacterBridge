using System;
using UnityEngine;

namespace CharacterBridge {
// Snapshot the view while the rendering camera still has its temporary orbit.
// In Unity view space the camera looks along -Z, so +Z points back to the lens.
public readonly struct RenderLens {
 public readonly Camera camera;
 public readonly Vector3 position,back;
 public readonly bool parallel;
 public readonly int frame,layer,priority;
 public RenderLens(Camera cam,int layer,int priority){
  camera=cam;this.layer=layer;this.priority=priority;frame=Time.frameCount;
  var m=cam.cameraToWorldMatrix;
  position=m.MultiplyPoint3x4(Vector3.zero);
  back=m.MultiplyVector(Vector3.forward).normalized;
  parallel=cam.orthographic;
 }
 public Vector3 Ray(Vector3 from)=>parallel?back:position-from;
 public bool Recent(int currentLayer)=>camera&&layer==currentLayer&&
    camera.gameObject.activeInHierarchy&&Time.frameCount-frame<=1&&
    (camera.cullingMask&(1<<layer))!=0;
 public static bool InFrame(Camera cam,Vector3 point){
  var s=cam.WorldToViewportPoint(point);
  return s.z>cam.nearClipPlane&&s.z<=cam.farClipPlane&&s.x>=-.15f&&s.x<=1.15f&&s.y>=-.15f&&s.y<=1.15f;
 }
}
// One target per visual instance. A cropped menu and a raid can coexist.
public sealed class VisualTarget {
 RenderLens sampled;
 uint run;
 float? locked;
 Transform turntable;
 float startYaw;
 static float Yaw(Transform t){
  var forward=t.forward;
  return Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
 }
 public bool Observe(Camera cam,Renderer skin,Vector3 focus,Vector3 pivot,int priority){
  return cam&&!(PortraitPlatform.Stereo&&cam.stereoEnabled)&&ObservePrepared(cam,skin,focus,pivot,priority);
 }
 // The preview renderer has already validated the active eye and XR layout.
 internal bool ObservePrepared(Camera cam,Renderer skin,Vector3 focus,Vector3 pivot,int priority){
  if(!cam||!skin||!skin.enabled||!skin.gameObject.activeInHierarchy||
     skin.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)return false;
  int layer=skin.gameObject.layer;
  if((cam.cullingMask&(1<<layer))==0)return false;
  if(sampled.frame==Time.frameCount&&sampled.camera&&sampled.layer==layer&&
     (sampled.priority>priority||sampled.priority==priority&&sampled.camera!=cam))return false;
  if(!RenderLens.InFrame(cam,focus)&&!RenderLens.InFrame(cam,pivot))return false;
  sampled=new RenderLens(cam,layer,priority);
  return true;
 }
 public bool TryRead(Renderer skin,out RenderLens lens){
  lens=sampled;
  return skin&&lens.Recent(skin.gameObject.layer);
 }
 public float? Heading(uint serial,float? fallback,Renderer skin,Vector3 pivot){
  return Heading(serial,fallback,skin,pivot,null);
 }
 // Lock the lens at the start of a dance, in the preview owner's frame.
 // Pelvis motion is animation, while a rotation of the owner is a user drag.
 public float? Heading(uint serial,float? fallback,Renderer skin,Vector3 pivot,Transform owner){
  if(serial!=run||!ReferenceEquals(owner,turntable)){
   run=serial;locked=null;turntable=owner;
  }
  if(!locked.HasValue&&TryRead(skin,out var lens)){
   var v=lens.Ray(pivot);
   if(v.x*v.x+v.z*v.z>1e-7f){
    locked=Mathf.Repeat(Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg,360);
    startYaw=owner?Yaw(owner):0;
   }
  }
  if(locked.HasValue&&owner)return Mathf.Repeat(locked.Value+Mathf.DeltaAngle(startYaw,Yaw(owner)),360);
  return locked??fallback;
 }
 public void Reset(){sampled=default;locked=null;turntable=null;run=0;}
}

public sealed class CameraGaze {
 readonly SkinnedMeshRenderer skin;
 readonly Transform head,left,right;
 internal readonly BlinkResponse recoil;
 readonly Quaternion headAxes;
 readonly int[] look=new int[4];
 readonly float[] weights=new float[4];
 Quaternion h,l,r;
 Camera active;
 int appliedFrame;
 bool held;
 public Vector3 Focus=>left&&right?(left.position+right.position)*.5f:head?head.position:skin.bounds.center;
 public float Turn=>held&&head?Quaternion.Angle(h,head.localRotation):0;
 public bool Held=>held;
 sealed class Filter {
  public Camera camera;
  public Vector2 head,eyes;
  public float last;
  public int frame=-1;
 }
 readonly Filter first=new Filter(),second=new Filter();
 public bool Ready=>head;
 public bool HasEyes=>left||right;
 public float EyeGain {get;set;}=1;
 public float HeadGain {get;set;}=1;
 public float Response {get;set;}=1;
 public float MaxYaw {get;set;}=25;
 public float MaxPitch {get;set;}=16;
 public void Tune(PmxPerformance data,float head,float eyes,float speed){
  HeadGain=Mathf.Clamp01(head);EyeGain=Mathf.Clamp01(eyes);Response=speed;
  if(data==null||data.eyes.Length==0)return;
  EyeGain*=Mathf.Clamp01(data.Get("gaze",.6f));
  MaxYaw=Mathf.Clamp(data.Get("eyeYaw",11),0,25);
  MaxPitch=Mathf.Clamp(data.Get("eyePitch",7),0,16);
 }
 public static bool Selected(bool enabled,bool all,bool preview,bool dancing,bool idle,bool dance,bool menuDance,bool raidDance){
  if(!enabled)return false;
  if(all)return true;
  if(!dancing)return preview&&idle;
  return dance&&(preview?menuDance:raidDance);
 }
 readonly float headResponse,eyeResponse;
 public CameraGaze(SkinnedMeshRenderer skin,RoleSettings.Gaze cfg=null):this(skin,cfg,null){}
 public CameraGaze(SkinnedMeshRenderer skin,RoleSettings.Gaze cfg,string[] eyes){
  headResponse=cfg?.headResponse??10;eyeResponse=cfg?.eyeResponse??23;
  this.skin=skin;
  var bones=skin.bones;var mesh=skin.sharedMesh;
  Transform Find(params string[] aliases){
   foreach(var name in aliases)foreach(var b in bones)
    if(b&&string.Equals(b.name,name,StringComparison.OrdinalIgnoreCase))return b;
   return null;
  }
  head=cfg!=null?Find(cfg.head):Find("head","Base HumanHead");
  left=cfg!=null?Find(cfg.left):Find("L_eye","eye_l","LeftEye","Eye.L");
  right=cfg!=null?Find(cfg.right):Find("R_eye","eye_r","RightEye","Eye.R");
  if(cfg==null&&eyes!=null&&eyes.Length>0){
   left=Find(eyes[0]);right=eyes.Length>1?Find(eyes[1]):null;
   MaxYaw=11;MaxPitch=7;
  }
  if(!head)return;
  var bind=mesh.bindposes[Array.IndexOf(bones,head)];
  headAxes=Quaternion.LookRotation(bind.MultiplyVector(Vector3.forward),bind.MultiplyVector(Vector3.up));
  recoil=new BlinkResponse(skin,head,left,right,headAxes*Vector3.right);
  var channels=cfg?.channels??new[]{"look_left_pose","look_right_pose","look_up_pose","look_down_pose"};
  for(int i=0;i<channels.Length;i++)look[i]=mesh.GetBlendShapeIndex(channels[i]);
 }
 public static void Angles(Vector3 direction,float threshold,float limit,out Vector2 head,out Vector2 eye)=>
  Split(direction,threshold,limit,25,16,1,1,out head,out eye);
 // Split one desired direction between the neck and the available eye travel.
 // A role can have a much smaller eye arc than the configured head threshold.
 void Solve(Vector3 direction,float threshold,float limit,out Vector2 headAim,out Vector2 eyeAim)=>
  Split(direction,threshold,limit,MaxYaw,MaxPitch,HasEyes?EyeGain:0,HeadGain,out headAim,out eyeAim);
 static void Split(Vector3 direction,float threshold,float limit,float yawCap,float pitchCap,float eyeGain,float headGain,
                   out Vector2 headAim,out Vector2 eyeAim){
  float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
  float pitch=-Mathf.Atan2(direction.y,Mathf.Sqrt(direction.x*direction.x+direction.z*direction.z))*Mathf.Rad2Deg;
  float angle=Vector3.Angle(Vector3.forward,direction);
  float visible=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(150,179,angle));
  var target=new Vector2(yaw,pitch)*visible;
  float eyes=Mathf.Clamp01(eyeGain);
  float neck=Mathf.Clamp01(headGain);
  Vector2 Travel(Vector2 a)=>new Vector2(Mathf.Clamp(a.x,-yawCap,yawCap),Mathf.Clamp(a.y,-pitchCap,pitchCap));
  // Threshold is the preferred eyes-only arc. Never reserve more of it
  // than the actual rig can cover, even below the configured threshold.
  var reserve=Travel(Vector2.ClampMagnitude(target,Mathf.Max(0,threshold)))*eyes;
  var turn=Vector2.ClampMagnitude(target-reserve,Mathf.Max(0,limit));
  // Negative pitch looks up. Keep the downward range independent.
  turn.y=Mathf.Clamp(turn.y,-30f,26f);
  headAim=turn*neck;
  // Let eyes take over when neck travel or head gain has been limited.
  eyeAim=Travel(reserve+(target-headAim-reserve)*eyes);
 }
 static Quaternion Offset(Quaternion axes,Vector2 e)=>axes*Quaternion.Euler(e.y,e.x,0)*Quaternion.Inverse(axes);
 public bool Apply(Camera cam,float threshold,float limit,float dt,bool keepMicro=false){
  if(!Ready||!cam||!skin||held||!RenderLens.InFrame(cam,Focus))return false;
  return Pose(new RenderLens(cam,skin.gameObject.layer,0),threshold,limit,dt,keepMicro,false);
 }
 // A skinned renderer can be evaluated before onPreCull. Hold this pose through
 // all passes and restore it once before the next animation and simulation step.
 public bool Hold(RenderLens lens,float threshold,float limit,float dt,bool keepMicro=false){
  if(held&&appliedFrame==Time.frameCount)return false;
  return Pose(lens,threshold,limit,dt,keepMicro,true);
 }
 bool Pose(RenderLens lens,float threshold,float limit,float dt,bool keepMicro,bool pin){
  var cam=lens.camera;
  if(!Ready||!skin||!skin.enabled||!skin.gameObject.activeInHierarchy||!lens.Recent(skin.gameObject.layer))return false;
  int frame=Time.frameCount;
  if(active==cam&&appliedFrame==frame)return false;
  Restore();
  var ray=lens.Ray(Focus);
  if(!(ray.sqrMagnitude>1e-8f))return false;
  var basis=head.rotation*headAxes;
  Solve(Quaternion.Inverse(basis)*ray,threshold,limit,out var desiredHead,out var desiredEye);
  dt=Mathf.Clamp(dt,0,1)*Mathf.Clamp(Response,.1f,5);
  var f=first.camera==cam?first:second.camera==cam?second:first.last<=second.last?first:second;
  float now=Time.unscaledTime;
  if(f.camera!=cam||now-f.last>.25f){
   // Thumbnails and equipment views can render only a single frame.
   f.camera=cam;f.frame=-1;f.head=desiredHead;f.eyes=desiredEye;
  }
  if(f.frame!=frame){
   f.frame=frame;f.last=now;
   f.head=Vector2.Lerp(f.head,desiredHead,1-Mathf.Exp(-headResponse*dt));
   f.eyes=Vector2.Lerp(f.eyes,desiredEye,1-Mathf.Exp(-eyeResponse*dt));
  }
  f.head=Vector2.ClampMagnitude(f.head,limit*Mathf.Clamp01(HeadGain));
  if(EyeGain<=0)f.eyes=Vector2.zero;
  h=head.localRotation;
  if(left)l=left.localRotation;
  if(right)r=right.localRotation;
  for(int i=0;i<look.Length;i++)if(look[i]>=0)weights[i]=skin.GetBlendShapeWeight(look[i]);
  active=cam;appliedFrame=frame;held=pin;
  head.rotation=Offset(basis,f.head)*head.rotation;
  var delta=Offset(head.rotation*headAxes,f.eyes);
  if(left)left.rotation=delta*left.rotation;
  if(right)right.rotation=delta*right.rotation;
  if(HasEyes&&EyeGain>0&&!keepMicro)for(int i=0;i<look.Length;i++)if(look[i]>=0)skin.SetBlendShapeWeight(look[i],0);
  return true;
 }
 public void After(Camera cam){if(!held&&active==cam)Restore();}
 public void Restore(){
  if(ReferenceEquals(active,null))return;
  active=null;held=false;
  if(head)head.localRotation=h;
  if(left)left.localRotation=l;
  if(right)right.localRotation=r;
  if(skin)for(int i=0;i<look.Length;i++)if(look[i]>=0)skin.SetBlendShapeWeight(look[i],weights[i]);
 }
}
}
