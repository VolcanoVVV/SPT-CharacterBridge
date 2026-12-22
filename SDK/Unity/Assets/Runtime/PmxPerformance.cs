using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CharacterBridge {
// Versioned, purely declarative data. No type, shader name or resource path from a role.
[Serializable] public sealed class PmxPerformance {
 [Serializable] public sealed class Link { public int index; public float gain; }
 [Serializable] public sealed class BoneDelta { public string bone; public float[] offset,rotation; }
 [Serializable] public sealed class Paint { public int slot,op; public float[] v; }
 [Serializable] public sealed class Morph {
  public string name,shape; public int type,lids; public Link[] links;
  public BoneDelta[] bones; public Paint[] materials; public int[] ids; public float[] values;
 }
 [Serializable] public sealed class Spring {
  public string bone; public int body,group,mask;
  public float frequency,damping,degrees,inertia,radius;
 }
 [Serializable] public sealed class Ball { public string bone; public int group,mask; public float[] offset; public float radius; }
 [Serializable] public sealed class Emotion { public string id,name; public Link[] targets; }
 [Serializable] public sealed class Layer { public int slot,kind; public float power,flow; }
 [Serializable] public sealed class Track { public string target; public float[] axis,keys;
  [NonSerialized] internal Emotion cue; public int action; }
 [Serializable] public sealed class Effect { public int slot,action; public float[] color; public float speed,wave,spark; }
 [Serializable] public sealed class Slider { public string id,name,group; public float value,min,max; }
 [Serializable] public sealed class Emitter {
  public string anchor; public int seed,count,action;
  public float radius,size,speed; public float[] offset,color;
 }
 public Emitter[] emitters;
 [NonSerialized] public Shader particles;
 public int version,vertices,blink;
 public string source;
 public float period;
 public Morph[] morphs;
 public Ball[] colliders;
 // Optional contact geometry. Columns are contiguous parent-first chains.
 [Serializable] public sealed class Volume {
  public string a,b;public float[] start,end;public float radius;
 }
 [Serializable] public sealed class Panel {
  public string[] bones; public int rows;
  public float travel,radius,cone,minWidth,maxWidth;
 }
 public Panel[] panels;
 public Volume[] volumes;
 public Spring[] springs;
 public Track[] tracks;
 public Layer[] surfaces;
 public Effect[] effects;
 public Emotion[] emotions;
 public string[] eyes;
 public Slider[] sliders;
 [NonSerialized] internal int[] order;
 [NonSerialized] internal Dictionary<string,Spring> springMap;
 [NonSerialized] readonly Dictionary<string,Slider> settings=new Dictionary<string,Slider>();
 public float Get(string key,float fallback=0)=>settings.TryGetValue(key,out var s)?s.value:fallback;
 public void Set(string key,float value){
  if(settings.TryGetValue(key,out var s)&&Finite(value))s.value=Mathf.Clamp(value,s.min,s.max);
 }
 static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
 static bool Range(float x,float a,float b)=>x>=a&&x<=b;
 static void Need(bool ok,string msg){if(!ok)throw new InvalidDataException("PMX: "+msg);}
 static void ArrayOf<T>(T[] data,int max) where T:class=>Need(data!=null&&data.Length<=max&&data.All(x=>x!=null),"invalid collection "+typeof(T).Name);
 static bool Word(string s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=52&&s.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-');
 static bool Vec(float[] a,int len,float limit)=>a!=null&&a.Length==len&&a.All(n=>Math.Abs(n)<=limit);
 static bool Group(int n,int mask)=>n>=0&&n<16&&mask>=0&&mask<=65535;
 public static PmxPerformance Parse(string json){
  Need(!string.IsNullOrEmpty(json)&&json.Length<=4194304,"size");
#if CB_IL2CPP
  var d=RigMetadata.ReadSettings<PmxPerformance>(json);
#elif CB_CLIENT
  var serializer=Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings{
   TypeNameHandling=Newtonsoft.Json.TypeNameHandling.None,MetadataPropertyHandling=Newtonsoft.Json.MetadataPropertyHandling.Ignore,
   MaxDepth=12,CheckAdditionalContent=true});
  using var reader=new StringReader(json);
  var d=serializer.Deserialize(reader,typeof(PmxPerformance)) as PmxPerformance;
#else
  var d=JsonUtility.FromJson<PmxPerformance>(json);
#endif
  Need(d!=null&&d.version==1&&d.source?.Length==64&&d.vertices>0&&d.vertices<=1000000&&Range(d.period,.1f,300),"header");
  d.Validate();return d;
 }
 void Validate(){
  if(emitters==null)emitters=Array.Empty<Emitter>();
  ArrayOf(emitters,8);
  foreach(var e in emitters)Need(Word(e.anchor)&&Range(e.action,-1,255)&&Range(e.count,1,128)&&Vec(e.offset,3,2)
   &&Vec(e.color,3,4)&&Range(e.size,.0002f,.08f)&&Range(e.speed,-4,4)&&Range(e.radius,.001f,2),"emitter");
  ArrayOf(morphs,1024);ArrayOf(springs,2048);ArrayOf(colliders,256);
  ArrayOf(tracks,96);ArrayOf(surfaces,256);ArrayOf(effects,32);ArrayOf(eyes,4);ArrayOf(sliders,64);ArrayOf(emotions,24);
  Need(blink>=-1&&blink<morphs.Length,"blink");
  foreach(var s in sliders){
   Need(Word(s.id)&&Word(s.name)&&Word(s.group)&&s.min>=-10000&&s.max<=10000&&s.min<s.max&&Range(s.value,s.min,s.max)&&!settings.ContainsKey(s.id),"slider");
   settings.Add(s.id,s);
  }
  Need(surfaces.Select(s=>s.slot).Distinct().Count()==surfaces.Length&&emotions.Select(e=>e.id).Distinct().Count()==emotions.Length,"duplicate binding");
  springMap=new Dictionary<string,Spring>();
  foreach(var s in springs){
   Need(Word(s.bone)&&Group(s.group,s.mask)&&!springMap.ContainsKey(s.bone)&&Range(s.radius,.0001f,.2f)&&Range(s.frequency,.1f,14)
    &&Range(s.damping,.01f,.99f)&&Range(s.degrees,.1f,80)&&Range(s.inertia,0,2),"spring "+s.bone);
   springMap.Add(s.bone,s);
  }
  if(panels==null)panels=Array.Empty<Panel>();
  if(volumes==null)volumes=Array.Empty<Volume>();
  ArrayOf(panels,16);ArrayOf(volumes,32);
  Need((panels.Length==0)==(volumes.Length==0),"panel volumes");
  var cloth=new HashSet<string>();
  foreach(var panel in panels){
   ArrayOf(panel.bones,512);
   Need(Range(panel.rows,2,64)&&panel.bones.Length>=panel.rows&&panel.bones.Length%panel.rows==0&&
    Range(panel.travel,.001f,.3f)&&Range(panel.radius,.001f,.12f)&&Range(panel.cone,1,85)&&
    Range(panel.minWidth,.2f,1)&&Range(panel.maxWidth,1,2),"panel dimensions");
   foreach(var bone in panel.bones)
    Need(springMap.ContainsKey(bone)&&cloth.Add(bone)&&cloth.Count<=512,"panel spring");
  }
  foreach(var v in volumes)Need(Word(v.a)&&Word(v.b)&&Vec(v.start,3,4)&&Vec(v.end,3,4)&&
   Range(v.radius,.001f,.5f)&&!cloth.Contains(v.a)&&!cloth.Contains(v.b),"panel volume");
  foreach(var c in colliders)Need(Word(c.bone)&&Group(c.group,c.mask)&&Vec(c.offset,3,4)&&Range(c.radius,.0001f,.5f),"collider");
  foreach(var l in surfaces)Need(l.slot>=0&&l.kind>=0&&l.kind<=7&&Range(l.power,0,2)&&Range(l.flow,-4,4),"surface");
  foreach(var e in effects)Need(e.slot>=0&&Range(e.action,-1,255)&&Vec(e.color,3,4)&&Range(e.speed,-8,8)&&Range(e.wave,0,2)&&Range(e.spark,0,3),"effect");
  foreach(var t in tracks){
   Need(Word(t.target)&&Range(t.action,-1,255)&&Vec(t.axis,3,1)&&t.keys!=null&&t.keys.Length>=4&&t.keys.Length<=256&&t.keys.Length%2==0,"track");
   float last=-1;
   for(int i=0;i<t.keys.Length;i+=2){
    Need(t.keys[i]>last&&Range(t.keys[i],0,1)&&Range(t.keys[i+1],-70,70),"keyframes");last=t.keys[i];
   }
   if(t.target.StartsWith("em_",StringComparison.Ordinal)){
    t.cue=emotions.SingleOrDefault(e=>e.id==t.target.Substring(3));
    Need(t.cue!=null&&t.keys.Where((v,i)=>(i&1)==1).All(v=>Range(v,0,1)),"expression curve");
   }
   Need(t.keys[0]==0&&last==1&&t.keys[1]==t.keys[t.keys.Length-1],"loop endpoints");
  }
  void Links(Link[] links){
   ArrayOf(links,512);
   foreach(var l in links)Need(l.index>=0&&l.index<morphs.Length&&Range(l.gain,-8,8),"morph reference");
  }
  foreach(var e in emotions){Need(Word(e.id)&&Word(e.name)&&settings.ContainsKey(e.id),"emotion");Links(e.targets);}
  int count=0;
  foreach(var m in morphs){
   Need(m.name!=null&&m.name.Length<=256&&Range(m.type,0,10)&&Range(m.lids,0,3),"morph");
   Links(m.links);ArrayOf(m.bones,1024);ArrayOf(m.materials,256);
   Need(m.ids!=null&&m.values!=null&&m.ids.Length*2==m.values.Length&&m.ids.All(v=>v>=0&&v<vertices)&&Vec(m.values,m.ids.Length*2,128),"UV");
   count+=m.ids.Length+m.links.Length+m.bones.Length+m.materials.Length;
   foreach(var b in m.bones)Need(Word(b.bone)&&Vec(b.offset,3,2)&&Vec(b.rotation,4,1.01f)&&b.rotation.Sum(v=>v*v)>.01f,"bone morph");
   foreach(var c in m.materials)Need(c.slot>=-1&&(c.op==0||c.op==1)&&Vec(c.v,28,10000),"material morph");
  }
  Need(count<250000,"morph budget");
  var seen=new byte[morphs.Length];var list=new List<int>();
  void Visit(int i,int depth){
   Need(depth<64&&seen[i]!=1,"morph cycle");
   if(seen[i]==2)return;
   seen[i]=1;foreach(var x in morphs[i].links)Visit(x.index,depth+1);seen[i]=2;list.Add(i);
  }
  for(int i=0;i<morphs.Length;i++)Visit(i,0);
  list.Reverse();order=list.ToArray();
 }
 public void Bind(SkinnedMeshRenderer skin){
  var m=skin.sharedMesh;int n=skin.sharedMaterials.Length;
  var bones=new HashSet<string>(skin.bones.Select(t=>t.name));
  Need(volumes.All(v=>bones.Contains(v.a)&&bones.Contains(v.b)),"volume binding");
  Need(eyes.Distinct().Count()==eyes.Length&&emitters.All(e=>bones.Contains(e.anchor))&&surfaces.Length==n&&m.vertexCount==vertices&&surfaces.All(l=>l.slot<n)&&effects.All(e=>e.slot<n)&&eyes.All(bones.Contains)&&
   tracks.All(t=>t.cue!=null||bones.Contains(t.target))&&springs.All(s=>bones.Contains(s.bone))&&colliders.All(b=>bones.Contains(b.bone)),"mesh binding");
  foreach(var r in morphs){
   Need((string.IsNullOrEmpty(r.shape)||m.GetBlendShapeIndex(r.shape)>=0)&&r.bones.All(b=>bones.Contains(b.bone))&&r.materials.All(x=>x.slot<n),"morph "+r.name);
  }
 }
}
}
