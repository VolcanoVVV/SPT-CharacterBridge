using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace CharacterBridge {
public sealed partial class Portrait {
 public enum Vision { Visible, Night, Thermal }
 static Material receiver;
 static readonly int ThermalAtlas=Shader.PropertyToID("_CBThermalAtlas"),ThermalST=Shader.PropertyToID("_CBThermalST");
 static readonly int Visibility=Shader.PropertyToID("_CBSceneVisibility");
 static readonly int State=Shader.PropertyToID("_CBSceneState"),Receiver=Shader.PropertyToID("_CBReceiver"),
  FootL=Shader.PropertyToID("_CBSceneLeft"),FootR=Shader.PropertyToID("_CBSceneRight"),
  AmbientTop=Shader.PropertyToID("_CBSceneSky"),AmbientBase=Shader.PropertyToID("_CBSceneFloor"),
  Solar=Shader.PropertyToID("_CBSceneSun"),Axis=Shader.PropertyToID("_CBSceneAxis"),
  Positions=Shader.PropertyToID("_CBLampPos"),Colors=Shader.PropertyToID("_CBLampRGB"),Directions=Shader.PropertyToID("_CBLampAxis");
 public static void SetSceneReceiver(Shader shader){
  if(receiver&&receiver.shader==shader)return;
  ActorShadows.ResetLights();Free(receiver);receiver=null;
  if(!shader)return;
  if(!shader.isSupported||shader.name!="Hidden/CharacterBridge/SceneReceiver")throw new NotSupportedException("SceneReceiver");
  // The player can strip Shader.get_passCount while retaining Material.passCount.
  var candidate=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
  try{
   if(candidate.passCount!=2)throw new NotSupportedException("SceneReceiver passes");
   receiver=candidate;
  }catch{Free(candidate);throw;}
 }
 static Vector4 RegionOf(Material m,int role){
  Vector4 v=m.HasProperty("_CBPart")?m.GetVector("_CBPart"):Vector4.zero;
  if(m.HasProperty("_Face")&&m.GetFloat("_Face")>.5f)v.x=1;
  if(m.HasProperty("_CBEye")&&m.GetVector("_CBEye").x>.5f)v.x=1;
  if(m.HasProperty("_CBKind")&&m.GetVector("_CBKind").x>.5f)v.w=1;
  if(m.HasProperty("_RainMaterial")){
   int wet=Mathf.RoundToInt(m.GetFloat("_RainMaterial"));
   if(wet==3)v.z=1;
   if(wet==5)v.w=1;
  }
  if(role>=0){
   if(role==1||role==3)v.x=1;
   if(role==6)v.z=1;
   if(role==2)v.y=1;
   if(role==4)v.w=1;
  }
  if(v.x>.5f||v.w>.5f){v.y=0;v.z=0;}
  return v;
 }
 static void DrawResponse(CommandBuffer cmd,Surface draw,int pass){
  if(!receiver)return;
  var regionState=default(VectorBinding);
  for(int i=0;i<draw.paint.Length;i++){
   if(draw.glass!=null&&draw.glass[i])continue;
   regionState.Write(cmd,Receiver,draw.regions[i]);
   if(pass==1){
    cmd.SetGlobalTexture(ThermalAtlas,draw.pens[i].atlas);
    cmd.SetGlobalVector(ThermalST,draw.pens[i].st);
   }
   cmd.DrawRenderer(draw.skin,receiver,i,pass);
  }
  if(pass==1)cmd.SetGlobalTexture(ThermalAtlas,Texture2D.whiteTexture);
  cmd.SetGlobalVector(Receiver,Vector4.zero);
 }
 // Thermal uses the same visible depth as the host. Supply only diffuse RGB
 // to the buffer copied by EFT at BeforeForwardAlpha. No later colour overlay.
 // Manually rendered scopes can stay disabled between Camera.Render calls.
 // Retain by actual use just like the visible camera pass.
 readonly Dictionary<Camera,(CommandBuffer buffer,int frame)> thermal=new Dictionary<Camera,(CommandBuffer,int)>();
 void ClearHeat(Camera cam){
  if(!thermal.TryGetValue(cam,out var entry))return;
  var cb=entry.buffer;
  if(cam)cam.RemoveCommandBuffer(CameraEvent.AfterGBuffer,cb);
  cb.Release();thermal.Remove(cam);
 }
 bool RecordHeat(Camera cam){
  ClearView(cam);
  if(!receiver||cam.actualRenderingPath!=RenderingPath.DeferredShading){
   ClearHeat(cam);Status="native sensor";return false;
  }
  if(!thermal.TryGetValue(cam,out var entry)){
   entry.buffer=new CommandBuffer{name="CharacterBridge thermal input"};
   try{cam.AddCommandBuffer(CameraEvent.AfterGBuffer,entry.buffer);}
   catch{entry.buffer.Release();throw;}
  }
  var cb=entry.buffer;
  thermal[cam]=(cb,Time.frameCount);
  cb.Clear();
  cb.SetRenderTarget(BuiltinRenderTextureType.GBuffer0,BuiltinRenderTextureType.CameraTarget);
  foreach(var s in draws)if(!s.preview)DrawResponse(cb,s,1);
  cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
  Status="thermal input";return true;
 }
 static Color Emitter(Light l){
  var c=l.color;
  if(l.useColorTemperature&&GraphicsSettings.lightsUseColorTemperature)c*=Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
  return c;
 }
 // Bounded selection per renderer, including beams that miss the pelvis.
 // Test head, torso and legs and keep alternates when a source is blocked.
 sealed class LightSet {
  const int Count=4, Shortlist=8;
  readonly Light[] best=new Light[Shortlist];
  readonly float[] scores=new float[Shortlist];
  readonly Vector3[] hits=new Vector3[Shortlist];
#if CB_IL2CPP
  readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector4> pos=new(Count),rgb=new(Count),axis=new(Count),facial=new(Count);
#else
  readonly Vector4[] pos=new Vector4[Count],rgb=new Vector4[Count],axis=new Vector4[Count],facial=new Vector4[Count];
#endif
  readonly Light[] current=new Light[Count];
  readonly Vector3[] target=new Vector3[Count],lastPos=new Vector3[Count];
  readonly float[] nextTest=new float[Count];
  int size;
  float refresh=-1;
  Vector3 lastCenter;
  public void Reset(){size=0;refresh=-1;}
  static float Score(Vector3 pt,Vector3 source,Vector3 dir,float cone,float invRange){
   var d=pt-source;float sq=d.sqrMagnitude,r=sq*invRange;
   if(r>=1)return 0;
   if(cone>=0&&Vector3.Dot(d,dir)+.15f<cone*Mathf.Sqrt(sq))return 0;
   return (1-r)*(1-r)/(1+6*r);
  }
  static bool Blocked(Vector3 src,Vector3 dst){
   var d=dst-src;
   return environmentMask!=0&&d.sqrMagnitude>.01f&&Physics.Linecast(src+.035f*d.normalized,dst,environmentMask,QueryTriggerInteraction.Ignore);
  }
  void Select(Surface s,Vector3 center,int layer,float now){
   Array.Clear(scores,0,Shortlist);
   var upper=s.head?s.head.position:center+Vector3.up*.36f;
   var lower=s.anchor?s.anchor.position-Vector3.up*.44f:center-Vector3.up*.37f;
   var mid=s.anchor?s.anchor.position:center;
   foreach(var l in ActorShadows.SceneLights()){
    if(!Surroundings.Allowed(l,layer))continue;
    var tr=l.transform;var src=tr.position;float range=l.range;
    if((center-src).sqrMagnitude>(range+1.5f)*(range+1.5f))continue;
    float cone=l.type==LightType.Spot?Surroundings.ConeLimit(l):-2;
    var dir=tr.forward;float inv=1/(range*range);
    var hit=center;float k=Score(center,src,dir,cone,inv);
    void Probe(Vector3 sample){float q=Score(sample,src,dir,cone,inv);if(q>k){hit=sample;k=q;}}
    Probe(upper);Probe(mid);Probe(lower);
    if(cone>=0){
     // The strongest point may be on an outstretched hand or at a boot.
     var beam=src+dir*Mathf.Max(0,Vector3.Dot(center-src,dir));
     var offset=beam-center;
     Probe(center+new Vector3(Mathf.Clamp(offset.x,-.62f,.62f),Mathf.Clamp(offset.y,-1.24f,.5f),Mathf.Clamp(offset.z,-.62f,.62f)));
    }
    float value=k*l.intensity*l.color.maxColorComponent;
    if(value<=Mathf.Max(.002f,scores[Shortlist-1]))continue;
    int j=Shortlist-1;
    while(j>0&&scores[j-1]<value){
     scores[j]=scores[j-1];best[j]=best[j-1];hits[j]=hits[j-1];j--;
    }
    scores[j]=value;best[j]=l;hits[j]=hit;
   }
   size=0;
   for(int j=0;j<Shortlist&&scores[j]>0&&size<Count;j++){
    var l=best[j];var src=l.transform.position;
    if(Blocked(src,hits[j]))continue;
    lastPos[size]=src;target[size]=hits[j]-center;
    current[size]=l;nextTest[size]=now+.075f;size++;
   }
   // Refresh a close beam more often. Reuse the bounded shortlist on
   // additional cameras and glass passes. Light pose and power are live.
   refresh=now+(s.distance<12?.022f:.15f);
  }
  // Older inline PMX receivers apply a second, high-contrast point light
  // after the painted facial shadow. Integrate most of that energy on the
  // head plane. Keep spots pixel-local so a flashlight can cross the face.
  public Vector3 FaceIrradiance(Surface s,int count,float amount){
   Vector3 origin=s.eyeL&&s.eyeR?(s.eyeL.position+s.eyeR.position)*.5f:s.head.position;
   var front=s.head.TransformDirection(Vector3.Cross(s.headRight,s.headUp)).normalized;
   Vector3 sum=Vector3.zero;
   for(int i=0;i<count;i++){
    facial[i]=rgb[i];
    if(axis[i].w>=0)continue;
    Vector3 ray=(Vector3)pos[i]-origin;
    float q=ray.sqrMagnitude*pos[i].w;
    if(q>=1)continue;
    float wrap=Mathf.Clamp01(.55f+.45f*Vector3.Dot(front,ray.normalized));
    float transfer=amount*.91f;
    float power=rgb[i].w*(1-q)*(1-q)/(1+6*q);
    sum+=(Vector3)rgb[i]*(power*transfer*(.055f+.20f*wrap));
    var faceColor=facial[i];faceColor.w*=1-transfer;facial[i]=faceColor;
   }
   return sum;
  }
  // Same lights, occlusion, range and cone as the body. No extra scene scan.
  public void MeasureFace(FaceLighting face,Vector3 at,int count,Vector3 sun,Vector3 solar,
                          CommandBuffer cb,float dt,bool reset,float transition,bool night){
   face.Begin(sun,solar);
   for(int i=0;i<count;i++){
    var ray=(Vector3)pos[i]-at;
    float q=ray.sqrMagnitude*pos[i].w;
    if(q>=1||ray.sqrMagnitude<1e-8f)continue;
    var dir=ray.normalized;
    float edge=axis[i].w;
    float gate=edge<0?1:Mathf.SmoothStep(0,1,Mathf.InverseLerp(edge,Mathf.Lerp(edge,1,.6f),-Vector3.Dot(dir,(Vector3)axis[i])));
    face.Add(dir,(Vector3)rgb[i]*(gate*rgb[i].w*(1-q)*(1-q)/(1+6*q)),edge<0);
   }
   face.Write(cb,dt,reset,transition,night);
  }
  public void BindFaceLight(CommandBuffer cb,bool face)=>cb.SetGlobalVectorArray(Colors,face?facial:rgb);
  public void EyeSource(Surface s,int count,ref Vector3 key,ref Color tint,ref float level,out float beam){
   beam=0;
   if(!s.head||count<=0)return;
   Vector3 pt=s.eyeL&&s.eyeR?(s.eyeL.position+s.eyeR.position)*.5f:s.head.position;
   float best=0;
   for(int i=0;i<count;i++){
    var delta=(Vector3)pos[i]-pt;
    float q=delta.sqrMagnitude*pos[i].w;
    if(q>=1||delta.sqrMagnitude<.00001f)continue;
    var dir=delta.normalized;
    float cone=axis[i].w;
    float spot=cone<0?1:Mathf.InverseLerp(cone,Mathf.Lerp(cone,1,.5f),-Vector3.Dot(dir,(Vector3)axis[i]));
    var c=rgb[i];float power=(1-q)*(1-q)*spot*c.w*Mathf.Max(c.x,c.y,c.z)/(1+8*q);
    if(power<=best)continue;
    best=power;key=dir;tint=new Color(c.x,c.y,c.z);
   }
   if(best>0){
    level=Mathf.Clamp01(level+.36f*best);
    beam=Mathf.InverseLerp(.65f,3.35f,best);
   }
  }
  // Measure broad, visible light only. Narrow cones remain pixel-local.
  public Color Bounce(int count,Vector3 at){
   Color result=Color.black;
   for(int i=0;i<count;i++){
    if(axis[i].w>=0)continue;
    float q=((Vector3)pos[i]-at).sqrMagnitude*pos[i].w;
    if(q>=1)continue;
    float power=rgb[i].w*(1-q)*(1-q)/(1+6*q);
    result+=new Color(rgb[i].x,rgb[i].y,rgb[i].z)*power;
   }
   return result;
  }
  public int Write(CommandBuffer cb,Surface s,Vector3 center,int layer,float now,float gain){
   if(gain<=0||s.distance>=40){Reset();return 0;}
   if(now>=refresh||now<refresh-.2f||(lastCenter-center).sqrMagnitude>.0225f){
    Select(s,center,layer,now);lastCenter=center;
   }
   int count=0;
   for(int i=0;i<size;i++){
    var l=current[i];
    if(!Surroundings.Allowed(l,layer)){refresh=-1;continue;}
    var tr=l.transform;var origin=tr.position;
    if(now>=nextTest[i]||(lastPos[i]-origin).sqrMagnitude>.0225f){
     if(Blocked(origin,center+target[i])){refresh=-1;continue;}
     lastPos[i]=origin;nextTest[i]=now+.075f;
    }
    var f=tr.forward;var col=Emitter(l);
    pos[count]=new Vector4(origin.x,origin.y,origin.z,1/(l.range*l.range));
    axis[count]=new Vector4(f.x,f.y,f.z,l.type==LightType.Spot?Surroundings.ConeLimit(l):-2);
    rgb[count++]=new Vector4(col.r,col.g,col.b,Mathf.Min(8,l.intensity)*gain*(1-CharacterDetail.Fade(s.distance,28,40)));
   }
   if(count>0){
    cb.SetGlobalVectorArray(Positions,pos);cb.SetGlobalVectorArray(Directions,axis);cb.SetGlobalVectorArray(Colors,rgb);
   }
   return count;
  }
 }
}
}
