using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
// Near portraits share the light axes across a body field and a tighter
// head field. Both use the installed role's own caster and receiver passes.
// No scene camera, game shadow atlas, lighting keywords or light settings are modified.
internal sealed class ActorShadows {
 static readonly int Map=Shader.PropertyToID("_CBSelfMap");
 static readonly int Origin=Shader.PropertyToID("_CBSelfOrigin");
 static readonly int AxisX=Shader.PropertyToID("_CBSelfX");
 static readonly int AxisY=Shader.PropertyToID("_CBSelfY");
 public static void ClearKey(CommandBuffer cb)=>cb.SetGlobalVector(LightAxis,Vector4.zero);
 static readonly int LightAxis=Shader.PropertyToID("_CBSelfLight");
 static readonly int FaceFocus=Shader.PropertyToID("_CBFaceFocus");
 public float faceFocus=1;
 static readonly int Options=Shader.PropertyToID("_CBSelfOptions");
 static readonly Vector3 Key=new Vector3(.26f,.40f,1).normalized;
 readonly int pass;
 public bool Available=>pass>=0;
 readonly Dictionary<int,(Light source,float until)> sources=new Dictionary<int,(Light,float)>();
 public float strength=.31f,softness=.56f;
 public Vector3 overrideLight;
 public ActorShadows(Material portrait){
  pass=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat)?portrait.FindPass("ActorDepth"):-1;
 }
 static float Power(Light l,int layer){
  if(!l||!l.isActiveAndEnabled||l.type!=LightType.Directional||(l.cullingMask&(1<<layer))==0)return 0;
  return l.intensity*l.color.maxColorComponent;
 }
 static Light[] lights;
 internal static void ResetLights(){lights=null;refresh=0;}
 static float refresh;
 internal static Light[] SceneLights(){
  float now=Time.unscaledTime;
  if(lights==null||now>=refresh||now<refresh-1){
#if UNITY_6000_5_OR_NEWER || CB_IL2CPP
   lights=Object.FindObjectsByType<Light>();
#else
   lights=Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
#endif
   refresh=now+.24f;
  }
  return lights;
 }
 internal Light Sun(int layer){
  var sun=RenderSettings.sun;
  if(Power(sun,layer)<=0){
   if(!sources.TryGetValue(layer,out var cache)||Time.unscaledTime>=cache.until){
    Light best=null;
    foreach(var candidate in SceneLights())
     if(Power(candidate,layer)>Power(best,layer))best=candidate;
    sources[layer]=cache=(best,Time.unscaledTime+1);
   }
   sun=cache.source;
  }
  return Power(sun,layer)>0?sun:null;
 }
 Vector3 Direction(Camera camera,int layer,bool preview,bool studio,Vector3 skyAxis,out float weight){
  weight=1;
  if(overrideLight.sqrMagnitude>.0001f)return overrideLight.normalized;
  if(studio)return Portrait.lighting.StudioAxis(camera);
  if(preview)return camera.transform.TransformDirection(new Vector3(-Key.x,Key.y,-Key.z));
  var sun=Sun(layer);
  float power=Power(sun,layer);
  if(power<=0){
   // Retain a diffuse daytime axis at the zero-power limit of the key.
   if(skyAxis.sqrMagnitude>.5f){weight=.38f;return skyAxis;}
   weight=.65f;return Key;
  }
  weight=Mathf.Lerp(.38f,1,Mathf.Clamp01(power*2));
  return -sun.transform.forward;
 }
 public static void Reset(CommandBuffer cb)=>cb.SetGlobalVector(Options,Vector4.zero);
 static readonly int Body=Shader.PropertyToID("_CBBodyDepthRT");
 static readonly int Detail=Shader.PropertyToID("_CBHeadDepthRT");
 public int quality=1;
 public bool Detailed {get;private set;}
 struct Field {
  public int id,size;
  public Vector4 origin,options;
  public Field(int id,int size,Vector3 center,float width,float strength,float softness){
   this.id=id;this.size=size;
   origin=new Vector4(center.x,center.y,center.z,1/width);
   options=new Vector4(strength,softness,size,width/size);
  }
  public void Bind(CommandBuffer cb){
   cb.SetGlobalVector(Origin,origin);
   cb.SetGlobalVector(Options,options);
   cb.SetGlobalTexture(Map,new RenderTargetIdentifier(id));
  }
 }
 Field body,detail;
 bool usingHead;
 public void Select(CommandBuffer cb,bool head){
  if(!Detailed||head==usingHead)return;
  (head?detail:body).Bind(cb);usingHead=head;
 }
 public void Release(CommandBuffer cb){
  Reset(cb);
  cb.SetGlobalTexture(Map,Texture2D.whiteTexture);
  if(Detailed)cb.ReleaseTemporaryRT(Detail);
  cb.ReleaseTemporaryRT(Body);
 }
 void Depth(CommandBuffer cb,Field f,SkinnedMeshRenderer skin,Material[] mats){
  cb.GetTemporaryRT(f.id,f.size,f.size,0,FilterMode.Point,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear);
  cb.SetGlobalVector(Origin,f.origin);
  cb.SetGlobalVector(Options,f.options);
  cb.SetRenderTarget(f.id);
  cb.SetViewport(new Rect(0,0,f.size,f.size));
  cb.ClearRenderTarget(false,true,Color.white);
  // Keep every caster: hands and accessories may pass in front of the face.
  for(int i=0;i<mats.Length;i++)cb.DrawRenderer(skin,mats[i],i,pass);
 }
 public bool Record(CommandBuffer cb,Camera camera,SkinnedMeshRenderer skin,Transform anchor,
                    bool preview,Material[] mats,Transform eyeL,Transform eyeR,Transform head,Vector3 headUp,
                    float headWidth,int height,float shadowWeight,bool studio,Vector3 skyAxis){
  Detailed=usingHead=false;
  // Toon shading must not reuse the previous actor's light when depth maps are disabled.
  var L=Direction(camera,skin.gameObject.layer,preview,studio,skyAxis,out float weight);
  cb.SetGlobalVector(LightAxis,L);
  if(pass<0||strength<=0)return false;
  // WTT clothing and first-person pieces use the host skeleton. Its origin
  // may be at the feet, so fit the light volume to this visible piece.
  var bounds=anchor?default(Bounds):skin.bounds;
  var center=anchor?anchor.position:bounds.center;
  float distance=camera.orthographic?0:Vector3.Distance(center,camera.transform.position);
  if(distance>=18)return false;
  int size=distance<4?1024:512;
  float width=anchor?Mathf.Max(1f,skin.sharedMesh.bounds.size.y*skin.transform.lossyScale.y*1.43f)
                    : Mathf.Max(.25f,bounds.size.magnitude*1.05f);
  if(!(width>0&&width<100))return false;

  var x=Vector3.Cross(Mathf.Abs(L.y)>.985f?Vector3.forward:Vector3.up,L).normalized;
  var y=Vector3.Cross(L,x);
  float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(10,18,distance));
  cb.SetGlobalVector(AxisX,x);cb.SetGlobalVector(AxisY,y);
  // Anchor the tighter kernel to the animated eyes, so that jaw and neck
  // receivers keep their original filtering as the head turns.
  Vector4 focus=Vector4.zero;
  if(eyeL&&eyeR&&faceFocus>0){
   Vector3 brow=(eyeL.position+eyeR.position)*.5f;
   if(head)brow+=head.rotation*headUp*.045f;
   focus=brow;
   focus.w=faceFocus*(1-CharacterDetail.Fade(distance,3,7));
  }
  cb.SetGlobalVector(FaceFocus,focus);
  float power=strength*fade*weight*shadowWeight;
  if(quality>0&&headWidth>0&&eyeL&&eyeR&&anchor&&distance<6){
   var eyes=(eyeL.position+eyeR.position)*.5f;
   var tr=camera.transform;
   float depth=Vector3.Dot(tr.forward,eyes-tr.position);
   float scale=Mathf.Abs(skin.transform.lossyScale.y);
   // Trigger on projected size, not distance alone: includes orthographic
   // previews and small thumbnails. No full-screen texture is allocated.
   float pixels=height*.1f*scale*Mathf.Abs(camera.projectionMatrix.m11)/(camera.orthographic?1:Mathf.Max(depth,.01f));
   float mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(64,155,pixels))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(3,6,distance)));
   if(depth>0&&mix>0&&headWidth*scale<width){
    int resolution=quality>=2&&pixels>240?2048:1024;
    if(quality>=2&&distance<3&&pixels>155)size=2048;
    detail=new Field(Detail,resolution,Vector3.Lerp(center,eyes,mix),Mathf.Lerp(width,headWidth*scale,mix),power,softness);
    Detailed=true;
    Depth(cb,detail,skin,mats);
   }
  }
  body=new Field(Body,size,center,width,power,softness);
  Depth(cb,body,skin,mats);
  body.Bind(cb);
  return true;
 }
}
}
