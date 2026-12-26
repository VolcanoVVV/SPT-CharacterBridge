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
 // Independent per camera and renderer. Store only the resolution decision,
 // never animated depth. Even a stationary face can receive a moving hand.
 internal sealed class Budget {
  bool smallBody,smallHead;
  internal void Reset(){smallBody=smallHead=false;}
  internal int BodySize(int normal,float distance,float pixels){
   smallBody=normal==512&&distance>=6&&pixels>0&&pixels<(smallBody?240:192);
   return smallBody?256:normal;
  }
  internal int HeadSize(int normal,float distance,float pixels){
   smallHead=normal==1024&&distance>=4&&pixels>0&&pixels<(smallHead?112:88);
   return smallHead?512:normal;
  }
 }
 internal int BodyPixels{get;private set;}
 internal int HeadPixels{get;private set;}
 internal int CasterDraws{get;private set;}
 // The basis is invariant under animation until the key direction changes.
 Vector3 lastLight,axisX,axisY;
 bool axesValid;
 void Axes(CommandBuffer cb,Vector3 light){
  if(!axesValid||light.x!=lastLight.x||light.y!=lastLight.y||light.z!=lastLight.z){
   axisX=Vector3.Cross(Mathf.Abs(light.y)>.985f?Vector3.forward:Vector3.up,light).normalized;
   axisY=Vector3.Cross(light,axisX);
   lastLight=light;axesValid=true;
  }
  cb.SetGlobalVector(AxisX,axisX);cb.SetGlobalVector(AxisY,axisY);
 }
 public bool Record(CommandBuffer cb,Camera camera,SkinnedMeshRenderer skin,Transform anchor,
                    bool preview,Material[] mats,Transform eyeL,Transform eyeR,Transform head,Vector3 headUp,
                    float headWidth,int height,float shadowWeight,bool studio,Vector3 skyAxis,
                    Bounds bounds,Budget budget){
  Detailed=usingHead=false;
  BodyPixels=HeadPixels=CasterDraws=0;
  // The light also drives the Toon pass when the depth fields are disabled.
  var L=Direction(camera,skin.gameObject.layer,preview,studio,skyAxis,out float weight);
  cb.SetGlobalVector(LightAxis,L);
  if(pass<0||strength<=0||shadowWeight<=0||weight<=0){budget?.Reset();return false;}
  bool anchored=anchor,ortho=camera.orthographic;
  var center=anchored?anchor.position:bounds.center;
  var tr=camera.transform;
  var position=tr.position;
  float distance=ortho?0:Vector3.Distance(center,position);
  if(distance>=18){budget?.Reset();return false;}
  int size=distance<4?1024:512;
  float scale=anchored?skin.transform.lossyScale.y:1;
  float width=anchored?Mathf.Max(1f,skin.sharedMesh.bounds.size.y*scale*1.43f)
                      :Mathf.Max(.25f,bounds.size.magnitude*1.05f);
  if(!(width>0&&width<100)){budget?.Reset();return false;}
  float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(10,18,distance));
  float power=strength*fade*weight*shadowWeight;
  if(!(power>0)){budget?.Reset();return false;}
  Axes(cb,L);
  bool pair=eyeL&&eyeR;
  bool canDetail=quality>0&&headWidth>0&&pair&&anchored&&distance<6;
  Vector3 eyes=pair&&(faceFocus>0||canDetail)?(eyeL.position+eyeR.position)*.5f:default;
  Vector4 focus=default;
  if(pair&&faceFocus>0){
   Vector3 brow=eyes;
   if(head)brow+=head.rotation*headUp*.045f;
   focus=brow;
   focus.w=faceFocus*(1-CharacterDetail.Fade(distance,3,7));
  }
  cb.SetGlobalVector(FaceFocus,focus);
  if(canDetail){
   float depth=Vector3.Dot(tr.forward,eyes-position);
   scale=Mathf.Abs(scale);
   float pixels=height*.1f*scale*Mathf.Abs(camera.projectionMatrix.m11)/(ortho?1:Mathf.Max(depth,.01f));
   float mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(64,155,pixels))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(3,6,distance)));
   if(depth>0&&mix>0&&headWidth*scale<width){
    int resolution=quality>=2&&pixels>240?2048:1024;
    if(quality>=2&&distance<3&&pixels>155)size=2048;
    if(budget!=null)resolution=budget.HeadSize(resolution,distance,pixels);
    detail=new Field(Detail,resolution,Vector3.Lerp(center,eyes,mix),Mathf.Lerp(width,headWidth*scale,mix),power,softness);
    Detailed=true;
    HeadPixels=resolution*resolution;
    Depth(cb,detail,skin,mats);
   }
  }
  if(!Detailed)budget?.HeadSize(0,0,0);
  if(budget!=null&&distance>=6){
   // Use the nearest possible view depth and the whole animated bounds.
   // Off-axis and zoomed subjects must not be demoted by distance alone.
   float radius=bounds.extents.magnitude;
   float nearest=Vector3.Dot(tr.forward,bounds.center-position)-radius;
   float footprint=nearest>0?height*radius*Mathf.Abs(camera.projectionMatrix.m11)/nearest:float.PositiveInfinity;
   size=budget.BodySize(size,distance,footprint);
  }else budget?.BodySize(0,0,0);
  body=new Field(Body,size,center,width,power,softness);
  BodyPixels=size*size;
  CasterDraws=mats.Length*(Detailed?2:1);
  Depth(cb,body,skin,mats);
  body.Bind(cb);
  return true;
 }
}
}
