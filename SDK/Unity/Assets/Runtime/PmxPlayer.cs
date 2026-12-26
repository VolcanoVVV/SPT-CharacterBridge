using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CharacterBridge {
// PMX colors are four independent channels. IL2CPP Vector4 indexers,
// constructors and equality are engine calls in the 5.0 interop assembly.
// Keep the same scalar operation order as the authoring renderer.
internal static class PmxMaterialMath {
 internal static Vector4 Four(float x,float y,float z,float w)=>
  new Vector4{x=x,y=y,z=z,w=w};
 internal static bool Equal(in Vector4 a,in Vector4 b)=>
  a.x.Equals(b.x)&&a.y.Equals(b.y)&&a.z.Equals(b.z)&&a.w.Equals(b.w);
 // Preserve the float rounding boundary between LerpUnclamped and
 // multiplying the channel. The Unity Editor can widen intermediates.
 static float Factor(float a,float b,float t)=>a+(b-a)*t;
 static float Blend(float x,float value,bool multiply,float weight)=>
  multiply?x*Factor(1f,value,weight):x+value*weight;
 static float Limit(float x)=>x<0?0:x>4?4:x;
 static void Channel(ref float tint,ref float edge,ref float gloss,float[] v,int i,bool multiply,float weight){
  float c=Blend(tint,v[i],multiply,weight);
  tint=Limit(Blend(c,v[16+i],multiply,weight));
  edge=Limit(Blend(edge,v[11+i],multiply,weight));
  float spec=v[20+i],light=v[4+i];
  gloss+=weight*((multiply?spec-1:spec)+.25f*(multiply?light-1:light));
 }
 internal static void Apply(ref Vector4 tint,ref Vector4 edge,ref Vector4 gloss,float[] v,bool multiply,float weight){
  Channel(ref tint.x,ref edge.x,ref gloss.x,v,0,multiply,weight);
  Channel(ref tint.y,ref edge.y,ref gloss.y,v,1,multiply,weight);
  Channel(ref tint.z,ref edge.z,ref gloss.z,v,2,multiply,weight);
  Channel(ref tint.w,ref edge.w,ref gloss.w,v,3,multiply,weight);
 }
}
// All mutable state is per visible clone. Restore before the next skeleton update.
public sealed class PmxPlayer:IDisposable {
 readonly PmxPerformance d;
 readonly SkinnedMeshRenderer skin;
 readonly Portrait fx;
 readonly PmxParticles[] emitters;
 readonly Mesh original,copy;
 readonly Material[] source,toon,paint;
#if CB_IL2CPP
 readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector2> uv,working;
#else
 readonly Vector2[] uv,working;
#endif
 readonly int[] shapes;
 readonly float[] targets,current,previous;
 readonly Dictionary<string,Transform> bones;
 readonly Dictionary<Transform,Pose> saved=new Dictionary<Transform,Pose>();
 readonly Vector4[] tint,gloss,edge,originalMmd;
 readonly Vector4[,] last;
 readonly bool[] ready,visibility;
 // Only direct, single-purpose multiplicative material switches are independent
 // of facial animation. Do not reclassify expression groups or additive tints.
 static bool IsSwitch(PmxPerformance.Morph m){
  return m.type==8&&m.materials.Length>0&&m.links.Length==0&&m.ids.Length==0&&m.bones.Length==0&&string.IsNullOrEmpty(m.shape)
   &&m.materials.All(row=>row.slot>=0&&row.op==0&&row.v[3]==0&&row.v[0]==0&&row.v[1]==0&&row.v[2]==0);
 }

 static readonly int[] Props=new[]{"_CBPlay","_CBPulse","_CBLight","_CBTint","_CBGloss","_CBEdge","_CBMmd"}.Select(Shader.PropertyToID).ToArray();
 readonly int[] applied;
 readonly int[] effects;
 readonly Transform head;
 Mesh boundMesh;
 bool dirtyUV,disposed;
 int active;
 float clock,lastDelta,blinkClock;
 public float FocusScale=1,BlinkRate=1,EyeContraction,ShadowOpacity=-1;
 public int ShadowSlot=-1;
 readonly PmxPerformance.Emotion pupil;
 public bool HasPupil=>pupil!=null;
 Vector2 gaze;
 public FacePose Face {get;set;}
 public FacePose.Mix Mix {get;set;}=FacePose.Mix.Normal;
 readonly System.Random fixations;
 float nextMove,travel,eyeDuration,percentile;
 Vector2 previousAim,targetAim,eyeOffset;
 public Vector2 EyeOffset=>eyeOffset;
 void MoveEyes(float dt){
  float gain=Face?.micro??1;
  if(gain<=0){eyeOffset=previousAim=targetAim=Vector2.zero;travel=nextMove=0;return;}
  if((leftLid>=0&&skin.GetBlendShapeWeight(leftLid)>5)||(rightLid>=0&&skin.GetBlendShapeWeight(rightLid)>5))return;
  nextMove+=dt;
  float interval=Mathf.Lerp(Face?.shortest??3,Face?.longest??5,percentile);
  if(nextMove>=interval){
   nextMove=Mathf.Min(dt,nextMove-interval);travel=nextMove;
   previousAim=eyeOffset;
   float angle=(float)fixations.NextDouble()*Mathf.PI*2;
   float magnitude=Mathf.Lerp(.48f,1,(float)fixations.NextDouble());
   targetAim=Vector2.Scale(new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)),new Vector2(1.38f,.72f))*magnitude;
   eyeDuration=Mathf.Lerp(.075f,.125f,(float)fixations.NextDouble());
   percentile=(float)fixations.NextDouble();
  }else travel+=dt;
  eyeOffset=Vector2.Lerp(previousAim,targetAim,Mathf.SmoothStep(0,1,travel/Mathf.Max(.001f,eyeDuration)));
 }
 public float Phase=>clock;
#if CB_CLIENT
 internal Rig ExtensionRig;
#endif
 public PmxPlayer(PmxPerformance data,SkinnedMeshRenderer renderer,Portrait rendererFx){
  d=data;skin=renderer;fx=rendererFx;
  pupil=Array.Find(data.emotions,e=>e.id=="pupil");
#if UNITY_6000_5_OR_NEWER || CB_IL2CPP
  fixations=new System.Random(renderer.GetEntityId().GetHashCode()^0x41c3);
#else
  fixations=new System.Random(renderer.GetInstanceID()^0x41c3);
#endif
  percentile=(float)fixations.NextDouble();
  d.Bind(skin);
  if(d.emitters.Length>0&&!d.particles)throw new InvalidOperationException("Particle shader missing");
  original=skin.sharedMesh;boundMesh=original;leftLid=original.GetBlendShapeIndex("L_blink_pose");
  rightLid=original.GetBlendShapeIndex("R_blink_pose");splitBlink=leftLid>=0;
  bones=skin.bones.ToDictionary(b=>b.name);
  bones.TryGetValue("head",out head);
  shapes=d.morphs.Select(m=>string.IsNullOrEmpty(m.shape)?-1:original.GetBlendShapeIndex(m.shape)).ToArray();
  targets=new float[shapes.Length];previous=new float[shapes.Length];current=new float[shapes.Length];
  visibility=new bool[shapes.Length];
  foreach(var e in d.emotions)if(e.targets.Length==1){
   var l=e.targets[0];
   visibility[l.index]|=l.gain==1&&IsSwitch(d.morphs[l.index]);
  }
  applied=new int[shapes.Length];
  source=skin.sharedMaterials;
  if(source.Any(m=>!m.HasProperty("_CBPlay")))throw new InvalidOperationException("PMX material contract");
  paint=fx?.InstancePaint(skin);
  if(paint!=null&&paint.Length!=source.Length)throw new InvalidOperationException("PMX slots");
  tint=new Vector4[source.Length];gloss=new Vector4[source.Length];edge=new Vector4[source.Length];
  originalMmd=source.Select(m=>m.GetVector("_CBMmd")).ToArray();
  last=new Vector4[source.Length,Props.Length];ready=new bool[source.Length];
  effects=Enumerable.Repeat(-1,source.Length).ToArray();
  if(d.morphs.Any(m=>m.ids.Length!=0)){
   uv=original.uv;
   if(uv.Length!=original.vertexCount)throw new InvalidOperationException("PMX UV0");
#if CB_IL2CPP
   working=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector2>(uv.Length);
#else
   working=(Vector2[])uv.Clone();
#endif
   copy=Object.Instantiate(original);copy.MarkDynamic();
   skin.sharedMesh=copy;fx?.UpdateInstanceMesh(skin);
  }
  toon=source.Select(x=>new Material(x){hideFlags=HideFlags.HideAndDontSave}).ToArray();
  skin.sharedMaterials=toon;
  emitters=d.emitters.Select(row=>new PmxParticles(row,d.particles,skin)).ToArray();
 }
 public void Restore(){
  if(disposed)return;
  foreach(var e in emitters)e.Hide();
  foreach(var it in saved)if(it.Key){it.Key.localPosition=it.Value.position;it.Key.localRotation=it.Value.rotation;}
  saved.Clear();
  if(skin)for(int j=0;j<active;j++){
   int i=applied[j];skin.SetBlendShapeWeight(shapes[i],previous[i]);
  }
  active=0;
 }
 // First-person route changes and body fitting can replace the shared mesh
 // after the PMX player was constructed. Keep morph names as the stable ABI
 // and refresh only the live blend-shape indices. Without this, Daniya's PMX
 // expression sliders continue writing the old mesh while Perlica appears
 // healthy because it has no PMX morph graph.
 void RefreshMeshBindings(){
  var mesh=skin?skin.sharedMesh:null;
  if(!mesh||mesh==boundMesh)return;
  active=0;
  boundMesh=mesh;
  leftLid=mesh.GetBlendShapeIndex("L_blink_pose");
  rightLid=mesh.GetBlendShapeIndex("R_blink_pose");
  splitBlink=leftLid>=0;
  for(int i=0;i<shapes.Length;i++)shapes[i]=string.IsNullOrEmpty(d.morphs[i].shape)?-1:mesh.GetBlendShapeIndex(d.morphs[i].shape);
 }
 Transform Save(string name){
  var t=bones[name];
  if(!saved.ContainsKey(t))saved.Add(t,new Pose(t.localPosition,t.localRotation));
  return t;
 }
 static Vector3 V(float[] a)=>new Vector3(a[0],a[1],a[2]);
 static float Ease(float[] keys,float t){
  for(int i=2;i<keys.Length;i+=2)if(t<=keys[i])
   return Mathf.SmoothStep(keys[i-1],keys[i+1],Mathf.InverseLerp(keys[i-2],keys[i],t));
  return keys[keys.Length-1];
 }
 static bool Match(int filter,int action)=>filter<0||filter==action;
 public void Look(Camera camera){
  if(!head||!camera||d.eyes.Length==0)return;
  Vector3 from=head.position,dir=camera.transform.position-from;
  var right=skin.transform.right;var up=skin.transform.up;var forward=skin.transform.forward;
  if(Vector3.Dot(dir,forward)<0)forward=-forward;
  float z=Mathf.Max(.001f,Vector3.Dot(dir,forward));
  Vector2 goal=new Vector2(Mathf.Atan2(Vector3.Dot(dir,right),z),-Mathf.Atan2(Vector3.Dot(dir,up),z))*Mathf.Rad2Deg;
  gaze=Vector2.Lerp(gaze,Vector2.ClampMagnitude(goal,12),1-Mathf.Exp(-lastDelta*10));
 }
 void UpdateProperty(int slot,int index,Vector4 value){
  if(ready[slot]&&PmxMaterialMath.Equal(last[slot,index],value))return;
  last[slot,index]=value;toon[slot].SetVector(Props[index],value);
  if(paint!=null&&paint[slot])paint[slot].SetVector(Props[index],value);
 }
 public void Step(float dt,int action=0,float actionSeconds=0){
  if(disposed||!skin)return;
  RefreshMeshBindings();
  Restore();
  dt=Mathf.Clamp(dt,0,.2f);lastDelta=dt;
  clock=Mathf.Repeat(clock+dt*d.Get("pace",1),d.period*256);
  float phase=Mathf.Repeat(clock/d.period,1);
  foreach(var emitter in emitters)emitter.Sample(action,clock,actionSeconds,d.Get("fx",1));
  Array.Clear(targets,0,targets.Length);
  foreach(var e in d.emotions){
   float v=d.Get(e.id);
   if(e.targets.Length!=1||e.targets[0].gain!=1||!visibility[e.targets[0].index])v*=Mix.manual;
   if(e==pupil&&EyeContraction>0&&Face?.selected!=true&&action==0)v=Mathf.Max(v,EyeContraction);
   foreach(var l in e.targets)targets[l.index]+=l.gain*v;
  }
  if(Face!=null&&Mix.manual>0)foreach(var c in Face.channels)
   if(c.morph>=0&&c.morph<targets.Length)targets[c.morph]+=c.value*Mix.manual;
  float Value(PmxPerformance.Track track){
   var tick=track.action>0?Mathf.Repeat(actionSeconds/d.period,1):phase;
   return Ease(track.keys,tick)*d.Get(track.action==0?"breath":"motion",1);
  }
  foreach(var t in d.tracks)if(t.cue!=null&&Match(t.action,action)){
   float w=Value(t)*Mix.clip;foreach(var link in t.cue.targets)targets[link.index]+=link.gain*w;
  }
  if(targets.Length>0)targets[Mathf.Clamp(Mathf.RoundToInt(d.Get("index")),0,targets.Length-1)]+=d.Get("weight")*Mix.manual;
  float smooth=d.Get("fade",.16f),k=smooth<.001f?1:1-Mathf.Exp(-4*dt/smooth);
  for(int i=0;i<targets.Length;i++){
   float goal=Mathf.Clamp01(targets[i]);
   current[i]=visibility[i]&&(goal==0||goal==1)?goal:Mathf.Lerp(current[i],goal,k);
   targets[i]=current[i]<.0001f?0:current[i];
  }
  if(d.blink>=0){
   // Roles with standard split blinks use their existing eyelid animation.
   if(!splitBlink){
    blinkClock=Mathf.Repeat(blinkClock+dt*d.Get("pace",1)*(blinkClock<.23f?1:BlinkRate),3.73f);
    float u=blinkClock;
    targets[d.blink]=Mathf.Max(targets[d.blink],d.Get("blink",1)*Mathf.SmoothStep(0,1,u/.062f)*Mathf.SmoothStep(1,0,(u-.086f)/.126f));
   }
  }
  foreach(int i in d.order){
   float v=targets[i]=Mathf.Clamp(targets[i],-1,1);
   if(v!=0)foreach(var l in d.morphs[i].links)targets[l.index]+=v*l.gain;
  }
  foreach(var t in d.tracks){
   if(t.cue!=null||!Match(t.action,action))continue;
   var at=Save(t.target);
   at.localRotation*=Quaternion.AngleAxis(Value(t),V(t.axis));
  }
  if(d.eyes.Length>0){
   MoveEyes(dt);
   // Look() is retained for SDK previews. In-game aiming is applied and
   // restored in CameraGaze, so no previous camera is sampled here.
   Vector2 aim=gaze*d.Get("gaze",.6f)+eyeOffset*((Face?.micro??1)*FocusScale);
   foreach(var name in d.eyes){
    var at=Save(name);
    at.localRotation*=Quaternion.Euler(aim.y,aim.x,0);
   }
  }
  // Authored eyelid morphs yield to an actual blink. The opposite eye,
  // eyebrows and mouth keep their expression. Unmarked morphs are additive.
  float Lid(int i)=>i<0?0:Mathf.Clamp01(skin.GetBlendShapeWeight(i)*.01f);
  float left=Lid(leftLid),right=Lid(rightLid);
  var one=PmxMaterialMath.Four(1,1,1,1);
  for(int i=0;i<toon.Length;i++){
   tint[i]=one;
   if(originalMmd[i].x>=3){
    // Restart from the live workshop template before applying material morphs.
    // Only the instance reads the eye override. Shared templates remain unchanged.
    float authored=source[i].GetVector(Props[6]).y;
    if(originalMmd[i].y!=authored){originalMmd[i].y=authored;ready[i]=false;}
    tint[i].w=i==ShadowSlot&&ShadowOpacity>=0?Mathf.Clamp01(ShadowOpacity):authored;
   }
   gloss[i]=default;edge[i]=one;effects[i]=-1;
  }
  bool change=false;
#if CB_CLIENT
  bool customExpression=ExtensionRig!=null&&API.Foundation.HasExpressions(ExtensionRig.P.id);
  var actor=customExpression?ExtensionRig.ExtensionActor:default;
#endif
  for(int i=0;i<targets.Length;i++){
   float a=targets[i];
#if CB_CLIENT
   if(customExpression){
    var expression=new API.Expression(d.morphs[i].name,Mathf.Clamp(a,-1,1));
    if(API.Foundation.Morph(actor,ref expression))a=expression.Weight;
   }
#endif
   if(a==0)continue;
   var m=d.morphs[i];
   if(m.lids!=0)a*=1-Mathf.Max((m.lids&1)!=0?left:0,(m.lids&2)!=0?right:0);
   if(shapes[i]>=0){
    applied[active++]=i;previous[i]=skin.GetBlendShapeWeight(shapes[i]);
    skin.SetBlendShapeWeight(shapes[i],Mathf.Clamp(previous[i]+100*a,-100,100));
   }
   foreach(var row in m.bones){
    var t=Save(row.bone);var q=row.rotation;
    var delta=Quaternion.SlerpUnclamped(Quaternion.identity,new Quaternion(q[0],q[1],q[2],q[3]).normalized,a);
    var rot=t.parent?Quaternion.Inverse(t.parent.rotation)*skin.transform.rotation:Quaternion.identity;
    t.localPosition+=rot*V(row.offset)*a;
    t.localRotation*=delta;
   }
   if(m.ids.Length>0){
    if(!change){
#if CB_IL2CPP
     uv.AsSpan().CopyTo(working.AsSpan());
#else
     Array.Copy(uv,working,uv.Length);
#endif
     change=true;
    }
    for(int j=0;j<m.ids.Length;j++)working[m.ids[j]]+=a*new Vector2(m.values[2*j],m.values[2*j+1]);
   }
   foreach(var row in m.materials){
    int start=row.slot<0?0:row.slot;
    int end=row.slot<0?toon.Length:row.slot+1;
    for(int slot=start;slot<end;slot++)
     PmxMaterialMath.Apply(ref tint[slot],ref edge[slot],ref gloss[slot],row.v,row.op==0,a);
   }
  }
  if(copy&&(change||dirtyUV)){
   var coords=change?working:uv;
   copy.uv=coords;
   // A private coverage mesh shares vertex indices with the PMX source.
   var currentMesh=skin.sharedMesh;
   if(currentMesh&&currentMesh!=copy&&currentMesh!=original&&currentMesh.vertexCount==coords.Length)
    currentMesh.uv=coords;
  }
  dirtyUV=change;
  for(int i=0;i<d.effects.Length;i++)if(Match(d.effects[i].action,action))effects[d.effects[i].slot]=i;
  float surfaceGain=d.Get("surface",1);
  foreach(var l in d.surfaces){
   int s=l.slot;
   Vector4 style=PmxMaterialMath.Four(l.kind,l.power*surfaceGain,l.flow,l.flow==0?0:clock);
   Vector4 pulse=default,light=default;
   if(effects[s]>=0){
    var e=d.effects[effects[s]];
    float time=e.action>0?actionSeconds:clock;
    pulse=PmxMaterialMath.Four(e.speed*time,e.wave,e.spark,d.Get("fx",1));
    light=PmxMaterialMath.Four(e.color[0],e.color[1],e.color[2],0);
   }
   Vector4 mmd=originalMmd[s],dye=tint[s];
   if(mmd.x>=3){mmd.y=Mathf.Clamp01(dye.w);dye.w=1;}
   UpdateProperty(s,0,style);UpdateProperty(s,1,pulse);UpdateProperty(s,2,light);
   UpdateProperty(s,3,dye);UpdateProperty(s,4,gloss[s]);UpdateProperty(s,5,edge[s]);
   UpdateProperty(s,6,mmd);ready[s]=true;
  }
 }
 bool splitBlink;
 int leftLid,rightLid;
 static void Release(Object o){if(!o)return;if(Application.isPlaying)Object.Destroy(o);else Object.DestroyImmediate(o);}
 public void Dispose(){
  if(disposed)return;
  Restore();disposed=true;
  if(skin){
   skin.sharedMaterials=source;
   if(copy&&skin.sharedMesh==copy){skin.sharedMesh=original;fx?.UpdateInstanceMesh(skin);}
  }
  if(paint!=null)for(int i=0;i<paint.Length;i++){
   var m=paint[i];if(!m)continue;
   m.SetVector("_CBMmd",originalMmd[i]);
   m.SetVector("_CBTint",Vector4.one);m.SetVector("_CBEdge",Vector4.one);
   m.SetVector("_CBPlay",Vector4.zero);m.SetVector("_CBPulse",Vector4.zero);m.SetVector("_CBLight",Vector4.zero);m.SetVector("_CBGloss",Vector4.zero);
  }
  foreach(var emitter in emitters)emitter.Dispose();
  foreach(var m in toon)Release(m);Release(copy);
 }
}
}
