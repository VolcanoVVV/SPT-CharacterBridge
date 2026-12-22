using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using CharacterBridge.Soft;
namespace CharacterBridge {
[Serializable] public sealed class ClipRule {
 public string clip;
 public float minDelay=4,maxDelay=10;
}
[Serializable] public sealed class SoftRegion {
 public string bone,shape,weightPrefix;
 public string[] weightBones;
 public float limitMM=4,frequency=4,damping=.72f;
 [Range(0,2)] public float response=1;
 public float minY,maxY;
}
[Serializable] public sealed class SpringPreset {
 public string group;
 public float frequency,damping,maxDegrees,inertia;
}
[Serializable] public sealed class Outfit {
 public ClipRule blink,ambient;
 public string action;
 public int actionId=1;
 public string[] actionBones,skirtRoots,contactPairs;
 public float damping=.38f,stiffness=.42f,slack=.04f,legRadius=.078f;
 public SoftRegion[] zones;
 public string[] anchors;
 public SpringPreset[] springs;
}
public sealed class Presentation : IDisposable {
 readonly Rig rig;
 readonly Timed eyes,idle;
 readonly EyeMicromotion micro;
 readonly NativeFace detail;
 public FacePose Face {get;set;}
 public bool PreviewFace {get;set;}
 public FacePose.Mix FaceMix {get;private set;}=FacePose.Mix.Normal;
 public float AmbientRotation {get;set;}=1;
 public float EarGain=1,TailGain=1,BlinkGain=1;
 public float BlinkRate=1;
 public float EyeMotionStrength {get;set;}=1;
 public bool EyeMotionActive=>micro?.Active??false;
 readonly Dictionary<int,PlayerTrack> actions=new Dictionary<int,PlayerTrack>();
 IPropRenderer propView;
 PlayerTrack dance;
 readonly Transform motionRoot;
 readonly ActionGrounding grounding;
 int playing;
 readonly Zone[] zones;
 readonly EZSoftBone skirt;
 readonly EZSoftBoneMaterial fabric;
 readonly Transform[] legs;
 readonly Outfit def;
 Vector3 last;
 float accumulator,tail,phase;
 float? facing;
 bool suspended=true;

 public int ActionId=>playing;
 public bool BodyAction=>dance!=null&&dance.DrivesBody;
 public bool Supports(int id)=>actions.ContainsKey(id);
 public float Duration=>actions.TryGetValue(1,out var first)?first.length:0;
 public bool ClothReady=>skirt;
 sealed class Timed {
  readonly PlayerTrack clip;
  public bool DrivesFace=>clip.DrivesFace;
  readonly ClipRule rule;
  readonly System.Random rng;
  float clock;
  void Reset(){clock=-Mathf.Max(.1f,Mathf.Lerp(rule.minDelay,rule.maxDelay,(float)rng.NextDouble()));}
  public Timed(ClipRule r,PlayerTrack c,System.Random random){rule=r;clip=c;rng=random;Reset();}
  public void Tick(GameObject model,float dt,bool on,Presentation owner,bool isBlink){
   clip.RotationGain=isBlink?1:owner.AmbientRotation;
   clip.IdleSettings=isBlink?null:owner.rig.P.art?.role?.idle;
   clip.EarGain=owner.EarGain;clip.TailGain=owner.TailGain;clip.FaceGain=isBlink?owner.BlinkGain:1;
   if(!on){if(clock>=0){clip.Sample(0);Reset();}return;}
   clock+=isBlink&&clock<0?dt*owner.BlinkRate:dt;if(clock<0)return;
   if(clock>=clip.length){clip.Sample(0);Reset();}
   else clip.Sample(clock);
  }
 }
 sealed class Zone {
  readonly Transform joint;
  readonly SkinnedMeshRenderer skin;
  readonly int plus,minus;
  readonly SoftRegion cfg;
  readonly RoleSettings.SoftSlider slider;
  Vector3 previous,velocity;
  float x,v;
  public float chest;
  public Zone(SoftRegion data,Transform bone,SkinnedMeshRenderer renderer,RoleSettings.SoftSlider[] sliders){
   slider=sliders?.FirstOrDefault(s=>data.shape.StartsWith(s.prefix,StringComparison.Ordinal));
   cfg=data;joint=bone;skin=renderer;
   plus=skin.sharedMesh.GetBlendShapeIndex(cfg.shape+"+");
   minus=skin.sharedMesh.GetBlendShapeIndex(cfg.shape+"-");
   if(plus<0||minus<0)throw new Exception("Soft shape missing "+cfg.shape);
  }
  bool primeSpeed=true;
  float TunedWeight(RoleSettings.SpringControls spring,Vector3 p,float dt,bool reset,float scale){
   var speed=(p-previous)/dt;
   float accel=primeSpeed?0:(speed.y-velocity.y)/dt;
   velocity=speed;
   primeSpeed=reset;
   if(reset||scale<=0||spring.travelMM<=0||spring.response<=0||spring.acceleration<=0){
    x=v=0;
    return 0;
   }
   float a=Mathf.Sign(accel)*Mathf.Min(spring.acceleration,Mathf.Max(0,Mathf.Abs(accel)-spring.threshold));
   float w=2*Mathf.PI*spring.frequency;
   float unit=Mathf.Max(1,cfg.limitMM);
   float maxMM=Mathf.Min(spring.travelMM,unit*RoleSettings.SpringControls.MaxGain);
   // Stop at the configured travel without storing energy against the end stop.
   float stop=maxMM*.001f/scale;
   int steps=Mathf.CeilToInt(dt*180);
   float h=dt/steps;
   for(int i=0;i<steps;i++){
    v-=h*(w*w*x+2*spring.damping*w*v+a*.25f*spring.response);
    x+=h*v;
    if(Mathf.Abs(x)>stop){
     x=Mathf.Sign(x)*stop;
     if(x*v>0)v=0;
    }
   }
   return Mathf.Clamp(x*1000*scale,-maxMM,maxMM)*100/unit;
  }
  public void Tick(float dt,bool reset,float gain){
   Vector3 p=joint.position;
   float multiplier=slider?.gain??1f;
   float weight;
   if(slider?.spring!=null){
    weight=TunedWeight(slider.spring,p,dt,reset,gain*multiplier*cfg.response);
   }else{
    if(reset||gain<=0||multiplier<=0){velocity=Vector3.zero;x=v=0;}
    else{
     var speed=(p-previous)/dt;
     float a=Mathf.Clamp((speed.y-velocity.y)/dt,-18,18);
     velocity=speed;
     float w=Mathf.Clamp(cfg.frequency,2,8)*6.283185f;
     int steps=Mathf.CeilToInt(dt*120);float h=dt/steps;
     for(int i=0;i<steps;i++){
      v-=h*(w*w*x+2*Mathf.Clamp(cfg.damping,.35f,1)*w*v+a*.25f);
      x=Mathf.Clamp(x+h*v,-.01f,.01f);
     }
    }
    weight=Mathf.Clamp(x*1000*gain*cfg.response/Mathf.Max(1,cfg.limitMM),-1,1)*100*multiplier;
   }
   previous=p;
   skin.SetBlendShapeWeight(plus,Mathf.Max(0,weight));
   skin.SetBlendShapeWeight(minus,Mathf.Max(0,-weight));
  }
 }
 public Presentation(Rig r,Dictionary<string,ClipData> clips,int seed):this(r,clips,seed,true){}
 public Presentation(Rig r,Dictionary<string,ClipData> clips,int seed,bool withActions){
  rig=r;def=r.P.outfit;
  var map=r.Skin.bones.ToDictionary(b=>b.name);
  motionRoot=map[r.P.root];
  grounding=new ActionGrounding(r.Model.transform,r.Skin,r.P);
  var rng=new System.Random(seed);
  Timed Rule(ClipRule c)=>c==null||string.IsNullOrEmpty(c.clip)?null:new Timed(c,new PlayerTrack(clips[c.clip],map,r.Skin),rng);
  eyes=Rule(def.blink);idle=Rule(def.ambient);
  detail=new NativeFace(r.Skin);
  micro=EyeMicromotion.Create(r.P.art?.role,r.Skin,seed);
  if(withActions)AddActions(clips,map);
  zones=(def.zones??Array.Empty<SoftRegion>()).Select(d=>new Zone(d,map[d.bone],r.Skin,r.P.art?.role?.soft)).ToArray();
  if(zones.Length>0){
   var profile=EquipmentProfile.Get(r.P,r.Skin);
   var binds=r.Skin.sharedMesh.bindposes;var bones=r.Skin.bones;
   for(int i=0;i<zones.Length;i++){
    var pos=(Vector3)binds[Array.IndexOf(bones,map[def.zones[i].bone])].inverse.GetColumn(3)*r.P.scale;
    float y=profile.Height(pos);
    if(y>.40f&&y<1.02f&&Mathf.Abs(pos.x-profile.Center(y).x)<profile.halfSpan*1.12f&&pos.z>=profile.Center(y).z-.01f)zones[i].chest=1;
   }
  }
  if(def.skirtRoots!=null&&def.skirtRoots.Length>2){
   legs=def.contactPairs.Select(n=>map[n]).ToArray();
   var roots=def.skirtRoots.Select(n=>map[n]).ToArray();
   skirt=r.Model.AddComponent<EZSoftBone>();
   skirt.rootBones.AddRange(roots);
   skirt.siblingConstraints=EZSoftBone.UnificationMode.Unified;skirt.closedSiblings=true;
   skirt.siblingRotationConstraints=false;skirt.simulateSpace=null;
   fabric=ScriptableObject.CreateInstance<EZSoftBoneMaterial>();
   fabric.damping=def.damping;fabric.stiffness=def.stiffness;fabric.slackness=def.slack;
   skirt.sharedMaterial=fabric;skirt.project=Contact;
   skirt.panelSize=r.P.art?.role?.hem?.panelSize??0;
   skirt.InitStructures();skirt.SetRestState();
  }
 }
 public void AddActions(Dictionary<string,ClipData> clips,Dictionary<string,Transform> map=null){
  if(map==null)map=rig.Skin.bones.ToDictionary(b=>b.name);
  foreach(var data in clips.Values){
   int id=data.emoteId>0?data.emoteId:(data.name==def.action?def.actionId:0);
   if(id>0)actions[id]=new PlayerTrack(data,map,rig.Skin,grounding);
  }
 }
 Vector3 Contact(Vector3 p,float _){
  float radius=def.legRadius*rig.VisualScale;
  for(int i=1;i<legs.Length;i+=2){
   Vector3 a=legs[i-1].position,ab=legs[i].position-a;
   var offset=p-a-ab*Mathf.Clamp01(Vector3.Dot(p-a,ab)/Mathf.Max(.0001f,ab.sqrMagnitude));
   if(offset.sqrMagnitude<radius*radius)p+=offset.normalized*radius-offset;
  }
  return p;
 }
 public void Animate(float dt,bool blink,bool ambient,int id,float elapsed,float? heading=null,float actorYaw=0){
  detail.Clear();micro?.Clear();
  grounding.BeginPose();
  if(id>0&&elapsed>=0&&actions.TryGetValue(id,out var selected)){
   if(dance!=selected)dance?.ClearFace();
   playing=id;dance=selected;facing=heading;
   phase=dance.Phase(elapsed);
   tail=Mathf.Clamp01(elapsed/.18f);
  }else if(dance!=null){
   tail=Mathf.Max(0,tail-dt/.18f);
   if(tail<=0){dance.ClearFace();dance=null;playing=0;facing=null;}
  }
  bool hasFace=dance?.DrivesFace??false;
  var pmx=rig.P.art?.role?.performance;
  if(dance!=null&&pmx!=null)foreach(var t in pmx.tracks)
   if(t.cue!=null&&(t.action<0||t.action==playing)){hasFace=true;break;}
  FaceMix=Face?.Resolve(PreviewFace,dance!=null,hasFace,Mathf.SmoothStep(0,1,tail))??FacePose.Mix.Normal;
  if(dance!=null){
   if(FaceMix.clip==0&&dance.FaceGain>0)dance.ClearFace();
   dance.SkipFace=FaceMix.clip==0;
   dance.FaceGain=FaceMix.clip;
  }
  eyes?.Tick(rig.Model,dt,blink && (!(dance?.DrivesBlink??false)||FaceMix.clip==0),this,true);
  idle?.Tick(rig.Model,dt,ambient && (!idle.DrivesFace || !(dance?.DrivesFace??false)),this,false);
  dance?.Sample(phase,Mathf.SmoothStep(0,1,tail),facing.HasValue?motionRoot:null,facing??0,actorYaw);
  if(propView==null&&dance?.Props?.Length>0)propView=dance.Props[0].CreateRenderer();
  propView?.Sample(dance?.Props,rig.Model.transform,motionRoot,rig.Skin,phase,facing??0);
  rig.contactDance=dance==null?0:Mathf.SmoothStep(0,1,tail);
  if(rig.motion!=null)rig.motion.DanceWeight=rig.contactDance;
  micro?.Tick(dt,EyeMotionStrength);
  detail.Apply(Face,FaceMix.manual);
 }
 public void PlantFeet(float dt,int mask,Transform actor,bool grounded){
  grounding.Plant(dt,mask,actor,grounded);
 }
 public void PlantFeet(float dt,int mask,Transform actor,bool grounded,bool sprint){
  grounding.Plant(dt,mask,actor,grounded,sprint,rig.WalkWeight);
 }
 public float GearDamping {get=>rig.GearDamping;set=>rig.GearDamping=Mathf.Clamp01(value);}
 public void Physics(float dt,float cloth,float soft,bool visible){
  var p=rig.Anchor.position;
  bool reset=suspended||dt>.12f||(p-last).sqrMagnitude>.36f;
  last=p;
  if(dt<=0)return;
  if(!visible&&suspended)return;
  suspended=!visible;
  foreach(var z in zones)z.Tick(dt,reset||suspended,soft*(1-GearDamping*z.chest));
  if(!skirt)return;
  if(reset||suspended||cloth<=0){skirt.RevertTransforms();skirt.SetRestState();accumulator=0;return;}
  accumulator=Mathf.Min(.0667f,accumulator+dt);
  if(accumulator<1f/60)return;
  fabric.stiffness=Mathf.Clamp(1-(1-def.stiffness)*cloth,.29f,1);
  while(accumulator>=1f/60){skirt.RevertTransforms();skirt.Simulate(1f/60);accumulator-=1f/60;}
 }
 public void Dispose(){
  rig.contactDance=0;rig.contact?.Reset();
  detail.Clear();propView?.Dispose();
  if(rig.Model&&rig.Skin){
   eyes?.Tick(rig.Model,0,false,this,true);
   idle?.Tick(rig.Model,0,false,this,false);
  }
  micro?.Clear();
  dance?.ClearFace();
  if(skirt){skirt.project=null;skirt.RevertTransforms();
   if(Application.isPlaying)UnityEngine.Object.Destroy(skirt);else UnityEngine.Object.DestroyImmediate(skirt);
  }
  if(fabric){if(Application.isPlaying)UnityEngine.Object.Destroy(fabric);else UnityEngine.Object.DestroyImmediate(fabric);}
 }
}
}
