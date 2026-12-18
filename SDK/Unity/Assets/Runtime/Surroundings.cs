using UnityEngine;
using UnityEngine.Rendering;

namespace com.volcano.characterbridge {
public sealed partial class Portrait {
 static float environmentMix,localMix,contactMix;
 static int environmentMask;
 public static void SetEnvironment(float strength,float local,float contact,int groundLayers){
  environmentMix=Mathf.Clamp01(strength);localMix=Mathf.Clamp01(local);
  contactMix=Mathf.Clamp01(contact);environmentMask=groundLayers;
 }
 sealed class Surroundings {
  readonly EF30Frame ef30;
  static readonly int Sky=Shader.PropertyToID("_CBEnvSky"),Floor=Shader.PropertyToID("_CBEnvFloor"),
   Sun=Shader.PropertyToID("_CBEnvSun"),Key=Shader.PropertyToID("_CBEnvDirection"),
   Local=Shader.PropertyToID("_CBEnvBulb"),LightColor=Shader.PropertyToID("_CBEnvColor"),
   Cone=Shader.PropertyToID("_CBEnvCone"),Left=Shader.PropertyToID("_CBEnvLeft"),Right=Shader.PropertyToID("_CBEnvRight");
  readonly WaterContact soles;
  float next=-1;
  Vector4 left,right;
  Light lamp;
  readonly LightSet sources=new LightSet();
  public EyeLight optic=EyeLight.Studio;
#if CB_CLIENT
  public GearPass.Frame gearLight;
  public Camera gearCamera;
  public int gearFrame=-1;
  void ShareGear(Camera cam,Vector3 dir,Color key,float lux,float open,float beam){
   gearCamera=cam;gearFrame=Time.frameCount;
   var tint=Color.Lerp(new Color(.72f,.8f,1),Color.white,open);
   float peak=Mathf.Max(.01f,key.maxColorComponent);
   gearLight=new GearPass.Frame{direction=dir,color=Color.Lerp(tint,key/peak,Mathf.Clamp01(.34f*lux+.63f*beam)),
    energy=Mathf.Clamp(.045f+lux*.73f+open*.26f+.18f*beam,.04f,1.22f)*
     (lighting==null?1:Mathf.Lerp(lighting.shadeGain,lighting.dayGain,open))};
  }
#endif
  public bool Relight{get;private set;}
  public bool Inline,OptOut;
  public int Selected{get;private set;}
  public Surroundings(Profile p,SkinnedMeshRenderer skin,bool host,bool native,bool acceptsEnvironment,bool useEF30=false){
   if(useEF30)ef30=new EF30Frame(skin);
   this.native=native;environment=acceptsEnvironment;
   if(p!=null&&!host&&p.chains!=null)soles=new WaterContact(skin,p);
  }
  static Vector4 Paint(Color c,float w)=>new Vector4(Mathf.Clamp01(c.r),Mathf.Clamp01(c.g),Mathf.Clamp01(c.b),w);
  static Vector4 Foot(Vector3 p){
   if(!Physics.Raycast(p+Vector3.up*.16f,Vector3.down,out var hit,.39f,environmentMask,QueryTriggerInteraction.Ignore)||hit.normal.y<.35f)return Vector4.zero;
   var a=hit.point;
   return new Vector4(a.x,a.y,a.z,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.016f,.16f,Mathf.Abs(a.y-p.y))));
  }
  internal static float ConeLimit(Light bulb)=>Mathf.Cos(bulb.spotAngle*.5f*Mathf.Deg2Rad);
  internal static bool Allowed(Light light,int layer)=>light&&light.isActiveAndEnabled&&light.intensity>0&&light.range>.01f&&
   (light.type==LightType.Point||light.type==LightType.Spot)&&(light.cullingMask&(1<<layer))!=0;
  static Light Nearest(Vector3 at,int layer){
   Light best=null;float score=.006f;
   foreach(var l in ActorShadows.SceneLights()){
    if(!Allowed(l,layer))continue;
    var delta=at-l.transform.position;
    float r=delta.sqrMagnitude/(l.range*l.range);
    if(r>=1)continue;
    if(l.type==LightType.Spot&&Vector3.Dot(delta.normalized,l.transform.forward)<ConeLimit(l))continue;
    float v=l.intensity*l.color.maxColorComponent*(1-r)*(1-r)/(1+4*r);
    if(v>score){score=v;best=l;}
   }
   if(best&&environmentMask!=0&&Physics.Linecast(at,best.transform.position,environmentMask,QueryTriggerInteraction.Ignore))return null;
   return best;
  }
  public float Gain=>cachedGain;
  static readonly int RigAxis=Shader.PropertyToID("_CBRigAxis"),RigCurve=Shader.PropertyToID("_CBRigCurve");
  readonly bool native,environment;
  bool wasActive;
  float cachedGain=1,lastSample=-1,cover,blocked,day,targetCover,targetBlocked;
  Vector3 previous;
  public bool Studio{get;private set;}
  public float ShadowWeight{get;private set;}=1;
  public void Reset(){next=lastSample=-1;lamp=null;sources.Reset();}
  public static void Clear(CommandBuffer cb){
   cb.SetGlobalVector(Sky,Vector4.zero);
   cb.SetGlobalVector(State,Vector4.zero);
   cb.SetGlobalVector(Receiver,Vector4.zero);
   cb.SetGlobalVector(LightColor,Vector4.zero);
   cb.SetGlobalVector(RigAxis,Vector4.zero);
   cb.SetGlobalVector(RigCurve,Vector4.zero);
  }
  void Rig(CommandBuffer cb,Surface s,Vector3 axis,float exposure,float fill,float key,float edge){
   if(native){
    cb.SetGlobalVector(RigAxis,new Vector4(axis.x,axis.y,axis.z,s.preview?1:0));
    cb.SetGlobalVector(RigCurve,new Vector4(exposure,fill,key,edge));
   }else{
    // Old shaders saturate immediately after multiplying. Roll off positive
    // exposure so white textiles retain detail without a per-pixel shoulder.
    float lift=Mathf.Max(0,exposure-1);
    LegacyGain(s,Mathf.Min(1,exposure)+lift/(1+6*lift));
   }
  }
  // Only the per-actor paint copies are changed. Always derive from the authored gain.
  void LegacyGain(Surface s,float value){
   if(native||Mathf.Abs(value-cachedGain)<.0001f)return;
   cachedGain=value;
   foreach(var mat in s.paint)if(mat.HasProperty("_StudioGain"))mat.SetFloat("_StudioGain",value*s.gain);
  }
  static bool Blocked(Vector3 origin,Vector3 ray,float range)=>
   environmentMask!=0&&Physics.Raycast(origin,ray,range,environmentMask,QueryTriggerInteraction.Ignore);
  static float Roof(Vector3 at){
   // Sample a small cone so a narrow beam or a doorway only partly blocks the sky.
   float value=Blocked(at,Vector3.up,28)?.4f:0;
   if(Blocked(at,new Vector3(.47f,1,.23f),24))value+=.3f;
   if(Blocked(at,new Vector3(-.47f,1,-.23f),24))value+=.3f;
   return value;
  }
  public void Write(CommandBuffer cb,Surface s,ActorShadows shadows,Camera camera,bool night){
   Clear(cb);optic=EyeLight.Studio;
   Relight=false;Selected=0;ShadowWeight=1;
   var setup=lighting;
   bool active=setup!=null&&(native||setup.legacy);
   bool upgraded=!OptOut&&active&&setup.sceneResponse&&(Inline||receiver);
   Studio=active&&s.preview;
   float mix=environmentMix*(1-CharacterDetail.Fade(s.distance,24,49));
   ef30?.Write(cb,s.skin,upgraded&&!s.preview&&!night&&mix>0,s.distance);
   if(s.preview||mix<=0||(!environment&&!active)){
    if(Studio){
     optic=SampleEyes(s,camera,setup.StudioAxis(camera),Mathf.Clamp01(.48f*setup.studioGain),Color.white,0);
     Rig(cb,s,setup.StudioAxis(camera),setup.studioGain,setup.fill,setup.key,setup.rim);
     ShadowWeight=setup.shadow;
    }else LegacyGain(s,1);
    Reset();
    return;
   }
   int layer=s.skin.gameObject.layer;
   var center=s.anchor?s.anchor.position+Vector3.up*.27f:s.skin.bounds.center;
   var sun=shadows.Sun(layer);
   float power=sun?Mathf.Max(0,sun.intensity):0;
   var key=power>0?-sun.transform.forward:Vector3.up;
   float now=Time.unscaledTime;
   bool reset=wasActive!=active||lastSample<0||now<lastSample||now-lastSample>2||(center-previous).sqrMagnitude>16;
   wasActive=active;
   if(reset||now>=next){
    next=now+(s.distance<10?.105f:.35f);
    lamp=!upgraded&&environment&&localMix>0&&s.distance<25?Nearest(center,layer):null;
    targetBlocked=power>0&&Blocked(center,key,35)?1:0;
    targetCover=active&&environmentMask!=0?Roof(center):0;
    left=right=Vector4.zero;
    if(contactMix>0&&environmentMask!=0&&s.distance<13&&soles!=null&&soles.Ready){
     left=Foot(soles.LeftSole);right=Foot(soles.RightSole);
    }
   }
   var upper=RenderSettings.ambientSkyColor;
   var lower=RenderSettings.ambientMode==AmbientMode.Flat?upper:RenderSettings.ambientGroundColor;
   float scale=RenderSettings.ambientMode==AmbientMode.Skybox?Mathf.Clamp(RenderSettings.ambientIntensity,0,2):1;
   float intensity=Mathf.Min(2,power),bulbs=localMix;
   float dt=now-lastSample;
   lastSample=now;previous=center;
   if(active){
    float response=reset?0:setup.transition;
    cover=LightingRig.Approach(cover,targetCover,dt,response);
    blocked=LightingRig.Approach(blocked,targetBlocked,dt,response);
    float daylight=LightingRig.Day(zenith,sun?power*sun.color.maxColorComponent:0,key.y,upper.grayscale*scale);
    day=LightingRig.Approach(day,daylight,dt,response);
    float roof=cover*setup.roof,open=day*(1-roof);
    intensity*=Mathf.Lerp(1,setup.sun,open)*(1-.88f*blocked);
    scale*=Mathf.Lerp(1,setup.sky,open)*(1-.78f*roof);
    bulbs*=Mathf.Lerp(setup.lights,1,open);
    ShadowWeight=Mathf.Lerp(1,1-.67f*blocked,mix);
    Rig(cb,s,key,Mathf.Lerp(1,Mathf.Lerp(setup.shadeGain,setup.dayGain,open),mix),
     mix*setup.bounce*(1-open),0,mix*setup.dayEdge*open*Mathf.Clamp01(intensity));
   }else{
    intensity*=1-.88f*targetBlocked;
    LegacyGain(s,1);
    cover=day=0;blocked=targetBlocked;
   }
   float eyeLux=Mathf.Clamp01(.55f*upper.grayscale*scale+.52f*intensity);
   var eyeColor=sun?Emitter(sun):Color.white;
   optic=SampleEyes(s,camera,key,eyeLux,eyeColor,0);
#if CB_CLIENT
   ShareGear(camera,key,eyeColor,eyeLux,active?day*(1-cover*setup.roof):eyeLux,0);
#endif
   if(upgraded){
    float open=day*(1-cover*setup.roof);
    if(reset)sources.Reset();
    Selected=sources.Write(cb,s,center,layer,now,bulbs);
    var eyeDir=key;
    sources.EyeSource(s,Selected,ref eyeDir,ref eyeColor,ref eyeLux,out float beam);
    optic=SampleEyes(s,camera,eyeDir,eyeLux,eyeColor,beam);
#if CB_CLIENT
    ShareGear(camera,eyeDir,eyeColor,eyeLux,open,beam);
#endif
    cb.SetGlobalVector(AmbientTop,Paint(upper*scale,1));
    cb.SetGlobalVector(AmbientBase,Paint(lower*scale,contactMix));
    cb.SetGlobalVector(Solar,Paint(sun?Emitter(sun):Color.white,Mathf.Clamp01(intensity)));
    cb.SetGlobalVector(Axis,key);cb.SetGlobalVector(FootL,left);cb.SetGlobalVector(FootR,right);
    cb.SetGlobalVector(State,new Vector4(mix,open,Selected,night?1:0));
    Relight=!Inline;
    return;
   }
   if(!environment)return;
   cb.SetGlobalVector(Sky,Paint(upper*scale,mix));
   cb.SetGlobalVector(Floor,Paint(lower*scale,contactMix));
   cb.SetGlobalVector(Sun,Paint(sun?sun.color:Color.white,intensity));
   cb.SetGlobalVector(Key,key);
   cb.SetGlobalVector(Left,left);cb.SetGlobalVector(Right,right);
   if(Allowed(lamp,layer)&&bulbs>0){
    var pos=lamp.transform.position;var forward=lamp.transform.forward;
    cb.SetGlobalVector(Local,new Vector4(pos.x,pos.y,pos.z,1/(lamp.range*lamp.range)));
    cb.SetGlobalVector(LightColor,Paint(lamp.color,Mathf.Min(5,lamp.intensity)*bulbs));
    cb.SetGlobalVector(Cone,new Vector4(forward.x,forward.y,forward.z,lamp.type==LightType.Spot?ConeLimit(lamp):-2));
   }else cb.SetGlobalVector(LightColor,Vector4.zero);
  }
 }
}
// Optional per-actor inputs for the Endfield 3 contract. No scene-wide
// searches or mutable shared materials. Null probes retain the sky/floor path.
internal sealed class EF30Frame {
 static readonly int ProbeX=Shader.PropertyToID("_CB30ProbeX"),ProbeZ=Shader.PropertyToID("_CB30ProbeZ"),
  ProbeY=Shader.PropertyToID("_CB30ProbeY"),Flex=Shader.PropertyToID("_CB30Flex");
 static readonly Vector3[] dirs={Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
 readonly Color[] colors=new Color[6];
 readonly Transform[] hinge=new Transform[4],ends=new Transform[4];
 readonly Vector4[] data=new Vector4[4];
 readonly Vector4[] targets=new Vector4[3],smooth=new Vector4[3];
 float next=-1,last=-1;
 Vector3 position;
 public EF30Frame(SkinnedMeshRenderer renderer){
  var bones=renderer.bones;
  for(int i=0;i<4;i++){
   string side=i%2==0?"_l":"_r";
   var a=(i<2?"calf":"lowerarm")+side;var b=(i<2?"foot":"hand")+side;
   foreach(var bone in bones)if(bone){if(bone.name==a)hinge[i]=bone;if(bone.name==b)ends[i]=bone;}
  }
 }
 static Vector4 Delta(Color a,Color b){
  var d=(a-b)*.5f;
  if(!(Mathf.Abs(d.r)<32&&Mathf.Abs(d.g)<32&&Mathf.Abs(d.b)<32))return Vector4.zero;
  return new Vector4(Mathf.Clamp(d.r,-.6f,.6f),Mathf.Clamp(d.g,-.6f,.6f),Mathf.Clamp(d.b,-.6f,.6f),1);
 }
 public void Write(CommandBuffer cb,SkinnedMeshRenderer renderer,bool active,float distance){
  for(int i=0;i<4;i++){
   var h=hinge[i];var e=ends[i];data[i]=Vector4.zero;
   if(!h||!h.parent||!e||distance>=20)continue;
   var p=h.position;var u=p-h.parent.position;var v=e.position-p;
   if(u.sqrMagnitude<1e-6f||v.sqrMagnitude<1e-6f)continue;
   float angle=1-Vector3.Dot(u.normalized,v.normalized);
   float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.012f,1.06f,angle))*(1-CharacterDetail.Fade(distance,13,20));
   data[i]=new Vector4(p.x,p.y,p.z,weight);
  }
  cb.SetGlobalVectorArray(Flex,data);
  if(!active||distance>=35){last=-1;Zero(cb);return;}
  float now=Time.unscaledTime;Vector3 centre=renderer.bounds.center;
  bool reset=last<0||now<last||now-last>1||(position-centre).sqrMagnitude>9;
  if(reset||now>=next){
   next=now+(distance<12?.125f:.38f);position=centre;
   var probes=LightmapSettings.lightProbes;
   SphericalHarmonicsL2 sh;
   if(probes!=null&&probes.count>0)LightProbes.GetInterpolatedProbe(centre,renderer,out sh);
   else sh=RenderSettings.ambientProbe;
   sh.Evaluate(dirs,colors);
   for(int i=0;i<3;i++)targets[i]=Delta(colors[2*i],colors[2*i+1]);
  }
  float k=reset?1:1-Mathf.Exp(-8*Mathf.Max(0,now-last));last=now;
  for(int i=0;i<3;i++)smooth[i]=Vector4.Lerp(smooth[i],targets[i],k);
  float fade=1-CharacterDetail.Fade(distance,24,35);
  cb.SetGlobalVector(ProbeX,smooth[0]*fade);cb.SetGlobalVector(ProbeY,smooth[1]*fade);cb.SetGlobalVector(ProbeZ,smooth[2]*fade);
 }
 static void Zero(CommandBuffer cb){
  cb.SetGlobalVector(ProbeX,Vector4.zero);cb.SetGlobalVector(ProbeY,Vector4.zero);cb.SetGlobalVector(ProbeZ,Vector4.zero);
 }
}

}
