using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace com.volcano.characterbridge {
// A depth-equal colour pass. Native renderers remain responsible for visibility,
// depth, motion, damage decals, shadows and sensor output.
public sealed class GearPass : IDisposable {
 public const string Original="原版渲染",Fill="仅光照适配",Semi="半写实 NPR",Toon="完整二次元 NPR";
 public enum Group { Wear, Weapon, Helmet }
 public struct Look {
  public string game;
  public Vector3 palette;
  public static Look From(Material[] materials){
   string key="";Vector3 sum=Vector3.zero;
   if(materials!=null)foreach(var m in materials){
    if(!m||!m.shader)continue;
    if(key.Length==0)key=m.GetTag("CBGameShader",false,"");
    if(!m.HasProperty("_CBStrokeTint"))continue;
    Vector4 zone=m.HasProperty("_CBPart")?m.GetVector("_CBPart"):Vector4.zero;
    if(zone.x>.5f||zone.w>.5f||zone.z>.5f)continue;
    Vector3 c=m.GetVector("_CBStrokeTint");
    if(c.sqrMagnitude>.002f)sum+=c.normalized*(zone.y>.5f?2:1);
   }
   float mean=(sum.x+sum.y+sum.z)/3;
   return new Look{game=key,palette=mean>.01f?Vector3.one+Vector3.ClampMagnitude((sum/mean-Vector3.one)*1.65f,.63f):Vector3.zero};
  }
 }
 // Ramp centre, transition, rim, shadow chroma. All game keys match generation 2 tags.
 static Vector4 Recipe(string key){
  switch(key){
   case "WutheringWaves":return new Vector4(.46f,.135f,1.13f,.23f);
   case "StarRail":return new Vector4(.49f,.065f,1.21f,.195f);
   case "Genshin":return new Vector4(.42f,.085f,.98f,.16f);
   case "Zenless":return new Vector4(.54f,.037f,1.32f,.21f);
   case "Endfield":return new Vector4(.51f,.17f,.83f,.095f);
   case "Honkai3":return new Vector4(.485f,.071f,1.09f,.185f);
   case "GirlsFrontline2":return new Vector4(.49f,.117f,.95f,.125f);
   case "Gakumas":return new Vector4(.43f,.15f,.87f,.155f);
   case "InfinityNikki":return new Vector4(.42f,.195f,1.16f,.18f);
   case "LoveDeepspace":return new Vector4(.45f,.22f,.85f,.086f);
   case "Neverness":return new Vector4(.48f,.091f,1.18f,.14f);
   case "Promilia":return new Vector4(.44f,.098f,.93f,.147f);
   case "Punishing":return new Vector4(.515f,.098f,1.08f,.116f);
   case "Snowbreak":return new Vector4(.49f,.135f,1.02f,.11f);
   case "UmaMusume":return new Vector4(.425f,.068f,.94f,.128f);
   default:return new Vector4(.49f,.143f,1,.13f);
  }
 }
 public struct Frame {
  public Vector3 direction;
  public Color color;
  public float energy;
 }
 public sealed class Options {
  public string mode=Semi,style="";
  public float brightness=1,fill=1,spec=1,texture=1,rim=.85f,width=1,ink=.67f,environment=.74f,mix=1,dye=.45f;
  public bool autoColor;
  public int budget=96;
 }
 const CameraEvent Phase=CameraEvent.BeforeForwardAlpha;
 readonly AssetBundle bundle;
 readonly Shader shader;
 readonly Dictionary<Camera,CommandBuffer> installed=new Dictionary<Camera,CommandBuffer>();
 readonly Stack<CommandBuffer> pool=new Stack<CommandBuffer>();
 readonly List<Camera> stale=new List<Camera>();
 readonly List<Material> inputs=new List<Material>(8);
 readonly HashSet<Renderer> submitted=new HashSet<Renderer>();
 readonly Plane[] planes=new Plane[6];
 readonly Dictionary<(Material,Group),Paint> cache=new Dictionary<(Material,Group),Paint>();
 readonly List<(Material,Group)> expired=new List<(Material,Group)>();
 static readonly int Key=Shader.PropertyToID("_CBGearKey"),Sky=Shader.PropertyToID("_CBGearSky"),
  Style=Shader.PropertyToID("_CBGearStyle"),Tone=Shader.PropertyToID("_CBGearTone"),
  Edge=Shader.PropertyToID("_CBGearEdge"),Control=Shader.PropertyToID("_CBGearControl"),Dye=Shader.PropertyToID("_CBGearDye");
 CommandBuffer buffer;
 Camera camera;
 int pass,cap;
 bool disposed,eligible;
 float nextPrune;
 public int Draws{get;private set;}
 public int Cached=>cache.Count;
 public int Attached=>installed.Count;
 public int Skipped{get;private set;}
 public int Hits{get;private set;}
 public GearPass(){
  using var stream=typeof(GearPass).Assembly.GetManifestResourceStream("CharacterBridge.Gear.bundle")??throw new FileNotFoundException("Gear payload");
  using var bytes=new MemoryStream();stream.CopyTo(bytes);
  bundle=AssetBundle.LoadFromMemory(bytes.ToArray());
  try{
   if(!bundle)throw new InvalidDataException("Gear bundle unavailable");
   shader=bundle.LoadAsset<Shader>("assets/editor/equipment1.shader");
   if(!shader||!shader.isSupported||shader.name!="Hidden/CharacterBridge/Gear1"||shader.passCount!=3)throw new NotSupportedException("Gear shader");
  }catch{if(bundle)bundle.Unload(true);throw;}
 }
 static bool Has(string text,params string[] words){
  foreach(var word in words)if(text.Contains(word))return true;
  return false;
 }
 // Classification happens at cache miss only. An opaque queue alone does not
 // distinguish a lens from its metal housing (e.g. rear lenses use queue 2000).
 static bool Recognized(Material src,string name){
  if(!src.shader||src.renderQueue>2499||src.renderQueue<1900||!src.HasProperty("_MainTex")||!(src.GetTexture("_MainTex") is Texture2D))return false;
  var shader=src.shader.name;
  if(shader!="p0/Reflective/Bumped Specular SMap"&&shader!="p0/Reflective/Bumped Specular SMap_Decal"&&
     shader!="p0/Reflective/Specular"&&shader!="Standard"&&shader!="Standard (Specular setup)")return false;
  if(src.GetTag("RenderType",false,"Opaque")!="Opaque"||src.IsKeywordEnabled("_ALPHATEST_ON")||
     src.HasProperty("_Mode")&&src.GetFloat("_Mode")!=0||src.HasProperty("_ZWrite")&&src.GetFloat("_ZWrite")==0)return false;
  if(Has(name,"_glass","lens","linza","visor","reticle","collimator","holo_dot","nightvision","thermal","screen","display","monitor","led_","_led","laser","flare","muzzleflash","beam","tracer","emiss","glow","lightcone","_lcd","_nvg","arms_","hands_","glove","_skin","blood","shadowonly"))return false;
  if(src.IsKeywordEnabled("_EMISSION")&&((src.HasProperty("_EmissionMap")&&src.GetTexture("_EmissionMap"))||
      src.HasProperty("_EmissionColor")&&src.GetColor("_EmissionColor").maxColorComponent>.01f))return false;
  return true;
 }
 sealed class Paint {
  public Material copy;
  public Shader original;
  public Texture baseTex,norm,spec;
  public int queue;
  public float touched,recheck;
  public void Release(){if(copy){if(Application.isPlaying)Object.Destroy(copy);else Object.DestroyImmediate(copy);copy=null;}}
 }
 static float Scalar(Material m,string prop,float fallback)=>m.HasProperty(prop)?m.GetFloat(prop):fallback;
 static void Link(Material m,Material src,string dst,string key,Texture map){
  if(!map)return;
  m.SetTexture(dst,map);m.SetTextureScale(dst,src.GetTextureScale(key));m.SetTextureOffset(dst,src.GetTextureOffset(key));
 }
 static Texture Map(Material m,string k)=>m.HasProperty(k)?m.GetTexture(k):null;
 Paint Create(Material src,Group group,float now){
  var p=new Paint{original=src.shader,queue=src.renderQueue,touched=now,recheck=now+1.3f,baseTex=Map(src,"_MainTex")};
  string name=src.name.ToLowerInvariant();
  if(!Recognized(src,name))return p;
  var m=p.copy=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
  try{
   bool gun=group==Group.Weapon;
   bool wood=Has(name,"wood","walnut","birch","laminat");
   bool polymer=!wood&&Has(name,"plastic","polymer","rubber","bakelite","grip","stock_","_stock","_pistolgrip","_pouch_hard");
   bool metal=!wood&&!polymer&&(gun||Has(name,"metal","steel","chain","buckle","titan","_bolt","_armor_plate"));
   bool fabric=!wood&&!polymer&&!metal&&group==Group.Wear;
   float hard=metal?1:group==Group.Helmet?.43f:polymer?.22f:wood?.12f:.055f;
   if(src.HasProperty("_Metallic"))hard=Mathf.Lerp(hard,Mathf.Clamp01(src.GetFloat("_Metallic")),.62f);
   string gloss=src.HasProperty("_SpecMap")?"_SpecMap":src.HasProperty("_MetallicGlossMap")?"_MetallicGlossMap":"_SpecGlossMap";
   p.norm=Map(src,"_BumpMap");p.spec=Map(src,gloss);
   Link(m,src,"_GBBase","_MainTex",p.baseTex);Link(m,src,"_GBNormal","_BumpMap",p.norm);Link(m,src,"_GBSpec",gloss,p.spec);
   Color tint=src.HasProperty("_Color")?src.GetColor("_Color"):Color.white;
   if(Scalar(src,"_HasTint",0)>0&&src.HasProperty("_BaseTintColor"))tint*=src.GetColor("_BaseTintColor");
   m.SetVector("_GBPaint",QualitySettings.activeColorSpace==ColorSpace.Linear?tint.linear:tint);
   float shiny=Scalar(src,"_Glossness",Scalar(src,"_Glossiness",.63f));
   float rough=Mathf.Clamp(.32f*shiny+.23f+.16f*hard,.21f,1);
   m.SetVector("_GBProps",new Vector4(hard,rough,p.norm?Mathf.Clamp(Scalar(src,"_NormalIntensity",Scalar(src,"_BumpScale",1)),0,1.5f):0,
     p.spec?Mathf.Clamp(Scalar(src,"_Specularness",1),0,2):0));
   m.SetVector("_GBType",new Vector4(fabric?1:0,wood?1:0,polymer?1:0,Mathf.Clamp(Scalar(src,"_NormalUVMultiplier",1)*Scalar(src,"_BumpTiling",1),.01f,64)));
   return p;
  }catch{p.Release();throw;}
 }
 Material Resolve(Material src,Group group,float now){
  var key=(src,group);
  if(cache.TryGetValue(key,out var p)){
   bool same=src.shader==p.original&&src.renderQueue==p.queue&&Map(src,"_MainTex")==p.baseTex&&now-p.touched<12;
   if(same&&now>=p.recheck){
    p.recheck=now+1.3f;
    if(p.copy){
     string gloss=src.HasProperty("_SpecMap")?"_SpecMap":src.HasProperty("_MetallicGlossMap")?"_MetallicGlossMap":"_SpecGlossMap";
     same=p.norm==Map(src,"_BumpMap")&&p.spec==Map(src,gloss);
    }
   }
   if(same){
    p.touched=now;Hits++;return p.copy;
   }
   cache.Remove(key);p.Release();
  }
  if(cache.Count>=768)return null;
  cache.Add(key,p=Create(src,group,now));return p.copy;
 }
 public void Recover(){
  stale.Clear();foreach(var k in installed.Keys)stale.Add(k);
  foreach(var k in stale)End(k);stale.Clear();
  Abort();
  float now=Time.unscaledTime;
  if(now<nextPrune)return;nextPrune=now+2;
  expired.Clear();foreach(var pair in cache)if(!pair.Key.Item1||now-pair.Value.touched>12)expired.Add(pair.Key);
  foreach(var k in expired){cache[k].Release();cache.Remove(k);}expired.Clear();
 }
 public void Begin(Camera cam,int budget){
  if(disposed||!cam)throw new InvalidOperationException("Gear camera unavailable");
  Abort();End(cam);
  camera=cam;cap=Mathf.Clamp(budget,1,256);Draws=Skipped=Hits=0;
  GeometryUtility.CalculateFrustumPlanes(cam,planes);
  buffer=pool.Count==0?new CommandBuffer{name="CharacterBridge / Gear 1.0"}:pool.Pop();
 }
 public void Subject(Options o,Look look,Frame light,float fade,bool lite){
  eligible=false;
  if(buffer==null||o.mode==Original||o.mix<=0||fade<=0||light.energy<=.004f||Draws>=cap)return;
  bool fill=o.mode==Fill,full=o.mode==Toon;
  pass=fill?0:lite?2:1;
  var style=Recipe(string.IsNullOrEmpty(o.style)?look.game:o.style);
  var c=Color.Lerp(Color.white,light.color,Mathf.Clamp01(o.environment));
  var axis=light.direction.sqrMagnitude>.001f?light.direction.normalized:Vector3.up;
  var color=look.palette.sqrMagnitude>.01f?look.palette:new Vector3(1-style.w*.46f,1,1+style.w*.81f);
  buffer.SetGlobalVector(Key,new Vector4(axis.x,axis.y,axis.z,Mathf.Clamp(light.energy,0,1.65f)));
  buffer.SetGlobalVector(Sky,new Vector4(c.r,c.g,c.b,0));
  buffer.SetGlobalVector(Style,style);
  buffer.SetGlobalVector(Tone,new Vector4(o.brightness,o.fill,o.spec,o.texture));
  buffer.SetGlobalVector(Edge,new Vector4(o.rim,o.width,o.ink,0));
  buffer.SetGlobalVector(Control,new Vector4(Mathf.Clamp01(fade*o.mix)*(fill?1:full?.92f:.65f),full?.94f:.42f,0,0));
  buffer.SetGlobalVector(Dye,new Vector4(color.x,color.y,color.z,o.autoColor?o.dye:0));
  eligible=true;
 }
 public bool InView(Renderer r)=>GeometryUtility.TestPlanesAABB(planes,r.bounds);
 public bool Full=>Draws>=cap;
 public void Draw(Renderer r,Group group){
  if(!eligible||Full||!r||!r.enabled||r.forceRenderingOff||!r.gameObject.activeInHierarchy||
     r.shadowCastingMode==ShadowCastingMode.ShadowsOnly||(camera.cullingMask&(1<<r.gameObject.layer))==0||
     r.isPartOfStaticBatch||!GeometryUtility.TestPlanesAABB(planes,r.bounds)||!submitted.Add(r))return;
  Mesh mesh=r is SkinnedMeshRenderer sm?sm.sharedMesh:r is MeshRenderer&&r.TryGetComponent<MeshFilter>(out var filter)?filter.sharedMesh:null;
  if(!mesh||mesh.subMeshCount==0)return;
  r.GetSharedMaterials(inputs);
  int n=Math.Min(mesh.subMeshCount,inputs.Count);
  float now=Time.unscaledTime;
  for(int i=0;i<n&&!Full;i++){
   var src=inputs[i];if(!src)continue;
   var m=Resolve(src,group,now);
   if(!m){Skipped++;continue;}
   buffer.DrawRenderer(r,m,i,pass);Draws++;
  }
  inputs.Clear();
 }
 public void Commit(){
  if(buffer==null)return;
  if(Draws>0){
   camera.AddCommandBuffer(Phase,buffer);
   installed.Add(camera,buffer);
   buffer=null;
  }
  Abort();
 }
 void Return(CommandBuffer cmd){cmd.Clear();if(pool.Count<6)pool.Push(cmd);else cmd.Release();}
 public void Abort(){
  if(buffer!=null){Return(buffer);buffer=null;}
  eligible=false;camera=null;submitted.Clear();inputs.Clear();
 }
 public void End(Camera cam){
  if(ReferenceEquals(cam,null)||!installed.TryGetValue(cam,out var cmd))return;
  if(cam)cam.RemoveCommandBuffer(Phase,cmd);
  installed.Remove(cam);Return(cmd);
 }
 public void Dispose(){
  if(disposed)return;disposed=true;
  Recover();foreach(var cmd in pool)cmd.Release();pool.Clear();
  foreach(var p in cache.Values)p.Release();cache.Clear();
  if(bundle)bundle.Unload(true);
 }
}
}
