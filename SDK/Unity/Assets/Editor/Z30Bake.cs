using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using CharacterBridge;

[Serializable] internal sealed class Z30Recipe {
 public int version=3;
 public string role;
 public Vector4 mix=Vector4.one,look=Vector4.one;
 public string caps="",grade="",iris="",facePair="";
 public Slot[] slots=Array.Empty<Slot>();
 [Serializable] internal sealed class Slot {
  public string name,d="",n="",m="",a="";
  public bool checkedSlot;
  public int region=-1,auxMode;
  public float normalStrength=1,metal=-1,gloss=-1;
 }
 public static Z30Recipe Load(string id){
  var json=File.ReadAllText(Z30Compiler.Recipe(id));
  var cfg=new Z30Recipe{version=0};
  JsonUtility.FromJsonOverwrite(json,cfg);
  if(cfg==null||cfg.version!=3||cfg.role!=id||cfg.slots==null)throw new InvalidDataException("Zenless30 配方版本或角色不符 "+id);
  return cfg;
 }
 public void Validate(string[] names){
  void Check(bool valid,string key){if(!valid)throw new InvalidDataException("Zenless30 配方 "+role+" "+key);}
  for(int i=0;i<4;i++)Check(mix[i]>=0&&mix[i]<=2&&look[i]>=0&&look[i]<=2,"强度区间 0..2");
  Check(names.Length==slots.Length&&names.Length>0&&names.Distinct().Count()==names.Length,"材质名重复或缺失");
  for(int i=0;i<slots.Length;i++){
   var row=slots[i];
   Check(row!=null&&row.checkedSlot&&row.name==names[i],"请逐项确认 "+names[i]);
   Check(row.region>=-1&&row.region<=4&&row.normalStrength>=0&&row.normalStrength<=2,row.name);
   Check(row.auxMode>=0&&row.auxMode<=2&&(row.auxMode==0)==string.IsNullOrEmpty(row.a),"A 布局 "+row.name);
   foreach(var v in new[]{row.gloss,row.metal})Check(v==-1||v>=0&&v<=1,row.name);
   Check(string.IsNullOrEmpty(row.m)||row.region==-1&&row.gloss==-1&&row.metal==-1,"M 与生成参数冲突 "+row.name);
  }
 }
}

internal static class Z30Bake {
 // Chart in eye-centred bind coordinates. R/G are independent left/right
 // thresholds. B stores front hair coverage, softened before light projection.
 const int Size=256;
 static float Sat(float v)=>Mathf.Clamp01(v);
 static float Bell(float x)=>Mathf.Exp(-x*x);
 static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
 internal static Color[] Chart(Mesh mesh,int[] kinds,Vector4 anchor){
  var rest=new List<Vector4>();mesh.GetUVs(4,rest);
  if(rest.Count!=mesh.vertexCount||anchor.w<=.0001f)throw new InvalidDataException("Zenless30 需要 UV5 绑定姿态和双眼锚点");
  var hair=new float[Size*Size];
  var face=new float[hair.Length];
  var p=rest.Select(v=>(Vector3)((v-anchor)/anchor.w)).ToArray();
  Vector2 XY(Vector3 v)=>new Vector2((v.x/7+.5f)*Size-.5f,(v.y/7+.5f)*Size-.5f);
  for(int i=0;i<kinds.Length;i++){
   if(kinds[i]!=1&&kinds[i]!=2)continue;
   var z=kinds[i]==1?face:hair;
   var tri=mesh.GetTriangles(i);
   for(int j=0;j<tri.Length;j+=3){
    Vector3 a=p[tri[j]],b=p[tri[j+1]],c=p[tri[j+2]];
    if(Mathf.Max(a.z,Mathf.Max(b.z,c.z))<=0)continue;
    var origin=XY(a);var u=XY(b)-origin;var v=XY(c)-origin;
    float det=Cross(u,v);
    if(Mathf.Abs(det)<.00001f)continue;
    var lo=Vector2.Max(Vector2.zero,origin+Vector2.Min(Vector2.zero,Vector2.Min(u,v)));
    var hi=Vector2.Min(Vector2.one*(Size-1),origin+Vector2.Max(Vector2.zero,Vector2.Max(u,v)));
    for(int y=Mathf.CeilToInt(lo.y);y<=hi.y;y++)for(int x=Mathf.CeilToInt(lo.x);x<=hi.x;x++){
     var q=new Vector2(x,y)-origin;
     float s=Cross(q,v)/det,t=Cross(u,q)/det;
     if(s<0||t<0||s+t>1)continue;
     z[y*Size+x]=Mathf.Max(z[y*Size+x],a.z+(b.z-a.z)*s+(c.z-a.z)*t);
    }
   }
  }
  var pixels=new Color[hair.Length];
  for(int i=0;i<pixels.Length;i++){
   int col=i%Size,row=i/Size;
   float x=((col+.5f)/Size-.5f)*7,y=((row+.5f)/Size-.5f)*7;
   float slope=0,cover=0;
   if(col>3&&col<Size-4&&row>3&&row<Size-4){
    if(face[i+3]>0&&face[i-3]>0)slope=Mathf.Clamp((face[i-3]-face[i+3])*1.8f,-.3f,.3f);
    for(int dy=-3;dy<=3;dy++)for(int dx=-3;dx<=3;dx++){
     int k=i+dy*Size+dx;
     if(hair[k]>Mathf.Max(.55f,face[k]-.025f))cover+=(4-Mathf.Abs(dx))*(4-Mathf.Abs(dy))/256f;
    }
   }
   float bulge=.12f*Bell(x*4)*Bell((y+1)*2);
   float threshold=.5f+.041f*Mathf.Abs(x)-.026f*y;
   float curve=.295f*(float)Math.Tanh(x*.77f)+.12f*slope+bulge*Mathf.Sign(x);
   pixels[i]=new Color(Sat(threshold+curve),Sat(threshold-curve),cover,1);
  }
  Debug.Log($"Z30 chart face={face.Count(x=>x>0)} cast={pixels.Count(x=>x.b>.1f)}");
  return pixels;
 }
 static Color Cap(int x,int y){
  int zone=y/64;
  float u=(x+.5f)/32-1,v=(y%64+.5f)/32-1;
  float strip=Bell((u+.25f*v-.32f)*(zone==3?13:5))*Bell((v-.21f)*1.45f);
  float panel=Bell((v+.08f*u-.54f)*(zone==2?11:6));
  float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.56f,1,u*u+v*v));
  float fill=zone==0?.12f:zone==1?.23f:zone==2?.76f:zone==3?1:.6f;
  return new Color(fill*(strip+.65f*panel+.22f*edge),fill*(strip+.72f*panel+.28f*edge),fill*(.96f*strip+.86f*panel+.41f*edge),1);
 }
 static Color Grade(int x,int y){
  float r=(x%16)/15f,g=y/15f,b=(x/16)/15f;
  float l=r*.24f+g*.66f+b*.1f;
  float bend=.105f*l*(1-l)*(2*l-1);
  return new Color(r+bend+(r-l)*.035f+.012f*l,g+bend+(g-l)*.031f,b+bend+.016f*(1-l),1);
 }
 static Color Iris(int x,int y){
  float t=x/255f;
  float v=t+t*(1-t)*(t-.38f)*.73f;
  return new Color(v*.985f,v,v+.022f*Bell((t-.54f)*5),1);
 }
 static Color DefaultControl(int kind,int finish,Z30Recipe.Slot slot,float luma){
  int region=kind==1||kind==4?0:kind==6||finish==7?3:kind==2||finish==2||finish==8?4:
    finish==1||finish==5||kind==5?2:1;
  if(slot.region>=0)region=slot.region;
  float gloss=region==0?.16f:region==1?.25f:region==2?.69f:region==3?.9f:.76f;
  float metal=region==3?.93f:region==2?.14f:0;
  return new Color((region+.5f)/5,slot.metal>=0?slot.metal:metal,
     slot.gloss>=0?slot.gloss:gloss*Mathf.Lerp(.59f,1.13f,Sat(1.33f*luma)),1);
 }

 static Color[] Luma(Texture input){
  var rt=RenderTexture.GetTemporary(128,128,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
  var old=RenderTexture.active;
  var tex=new Texture2D(128,128,TextureFormat.RGBA32,false,true);
  try{
   Graphics.Blit(input?input:Texture2D.whiteTexture,rt);
   RenderTexture.active=rt;
   tex.ReadPixels(new Rect(0,0,128,128),0,0,false);
   return tex.GetPixels();
  }finally{
   RenderTexture.active=old;
   RenderTexture.ReleaseTemporary(rt);
   UnityEngine.Object.DestroyImmediate(tex);
  }
 }
 public static void Verify(string id,string[] names,Material[] mats,Shader portrait){
  bool enabled=Z30Compiler.Enabled(id);
  if(!enabled&&portrait.FindPropertyIndex("_Z30Mix")<0&&mats.All(m=>!m.HasProperty("_Z30Mix")))return;
  void Require(bool ok,string key){if(!ok)throw new InvalidDataException(id+" Zenless 3.0 回读失败 "+key);}
  Require(enabled&&mats.Length==names.Length,"配方或槽位");
  var cfg=Z30Recipe.Load(id);cfg.Validate(names);
  var check=new Material(portrait);
  try{
   bool Version(Material m)=>m.shader.isSupported&&m.GetTag("CBGameShader",false)=="Zenless"&&m.GetTag("CBZenlessShader",false)==Z30Compiler.Version(id);
   var face40=Z30Compiler.FaceEnabled(id)?Z40Recipe.Load(id):null;
   Require((face40!=null)==(check.GetTag("CBFaceLighting",false)=="1"),"face contract");
   Require(Version(check)&&check.HasProperty("_Z30M"),"Portrait");
   for(int j=0;j<mats.Length;j++){
    var mat=mats[j];var row=cfg.slots[j];
    Require(Version(mat)&&mat.GetVector("_Z30Mix")==cfg.mix&&mat.GetVector("_Z30Look")==cfg.look,names[j]);
    void Data(string key,int w=0,int h=0){
     var t=mat.GetTexture("_Z30"+key);
     Require(t&&!t.isDataSRGB&&(w==0||t.width==w&&t.height==h),row.name+" "+key);
    }
    if(face40!=null)Require(mat.GetVector("_Z40Shape")==face40.Shape&&mat.GetVector("_Z40Detail")==face40.Detail,"face tuning");
    Data("M");Data("Caps",64,320);Data("Face",256,256);Data("Eyes",256,1);Data("Lut",256,16);
    if(!string.IsNullOrEmpty(row.n))Data("N");
    if(row.auxMode>0)Data("A");
    if(!string.IsNullOrEmpty(row.d))Require(mat.GetTexture("_MainTex")&&mat.GetTexture("_MainTex").isDataSRGB,row.name+" D");
    Require(mat.GetVector("_Z30Layer")==new Vector4(string.IsNullOrEmpty(row.n)?0:row.normalStrength,row.auxMode,
      string.IsNullOrEmpty(cfg.facePair)?0:1,string.IsNullOrEmpty(cfg.iris)?0:1),row.name+" layer");
   }
   Debug.Log("Z30 BUNDLE PASS "+id+" slots="+names.Length);
  }finally{UnityEngine.Object.DestroyImmediate(check);}
 }
 public static void Apply(string id,SkinnedMeshRenderer skin,string[] names,string input,string folder){
  var cfg=Z30Recipe.Load(id);cfg.Validate(names);
  var mats=skin.sharedMaterials;
  var perf=PmxPerformance.Parse(File.ReadAllText(input+"Performance.json"));
  if(mats.Length!=names.Length||skin.sharedMesh.subMeshCount!=mats.Length||
     mats.Any(m=>!m||!m.HasProperty("_Z30Mix")||m.GetTag("CBZenlessShader",false)!=Z30Compiler.Version(id)))
   throw new InvalidDataException("Zenless 3.0 着色器与槽位不匹配 "+id);
  var kinds=new int[names.Length];
  foreach(var layer in perf.surfaces)kinds[layer.slot]=layer.kind;
  if(!kinds.Contains(1)||!kinds.Contains(2))throw new InvalidDataException("请在 PMX 表演配方确认脸和头发");
  var anchor=mats[0].GetVector("_CBWaveAnchor");
  var registered=new Dictionary<string,Texture2D>(StringComparer.OrdinalIgnoreCase);
  string root=Path.GetDirectoryName(Z30Compiler.Recipe(id));
  Texture2D Save(string name,Texture2D tex,bool chart=false){
   tex.name="Z30_"+name;
   tex.wrapMode=chart?TextureWrapMode.Clamp:TextureWrapMode.Repeat;
   tex.filterMode=chart?FilterMode.Bilinear:FilterMode.Trilinear;
   tex.Apply(!chart,false);
   string path=folder+"/"+tex.name+".asset";
   var old=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
   if(old){
    EditorUtility.CopySerialized(tex,old);EditorUtility.SetDirty(old);
    UnityEngine.Object.DestroyImmediate(tex);return old;
   }
   if(File.Exists(path))throw new InvalidDataException("输出冲突 "+path);
   AssetDatabase.CreateAsset(tex,path);return tex;
  }
  Texture2D Read(string name,bool srgb=false,bool chart=false,int w=0,int h=0){
   if(string.IsNullOrEmpty(name)||!System.Text.RegularExpressions.Regex.IsMatch(name,@"^[\w .()-]+\.png$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
    throw new InvalidDataException("仅限配方同目录 PNG "+name);
   string path=Path.Combine(root,name);
   if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(path);
   string key=name+"_"+srgb+"_"+chart;
   if(!registered.TryGetValue(key,out var tex)){
    byte[] raw=File.ReadAllBytes(path);
    int Dim(int pos)=>(raw[pos]<<24)|(raw[pos+1]<<16)|(raw[pos+2]<<8)|raw[pos+3];
    if(raw.Length<32||Dim(0)!=unchecked((int)0x89504E47)||Dim(4)!=0x0D0A1A0A||Dim(12)!=0x49484452||Dim(16)<=0||Dim(20)<=0||Dim(16)>4096||Dim(20)>4096)
     throw new InvalidDataException("PNG 最大 4096 "+name);
    if(w>0&&(w!=Dim(16)||h!=Dim(20)))throw new InvalidDataException("PNG 尺寸 "+name+" 需要 "+w+"×"+h);
    tex=new Texture2D(2,2,TextureFormat.RGBA32,!chart,!srgb);
    if(!tex.LoadImage(raw)){UnityEngine.Object.DestroyImmediate(tex);throw new InvalidDataException(path);}
    tex=Save("Input"+registered.Count,tex,chart);
    registered.Add(key,tex);
   }
   if(w>0&&(w!=tex.width||h!=tex.height))throw new InvalidDataException("PNG 尺寸 "+name+" 需要 "+w+"×"+h);
   return tex;
  }
  Texture2D Table(string file,string label,int w,int h,Func<int,int,Color> fn){
   if(!string.IsNullOrEmpty(file))return Read(file,false,true,w,h);
   var t=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
   var px=new Color[w*h];
   for(int k=0;k<px.Length;k++)px[k]=fn(k%w,k/w);
   t.SetPixels(px);return Save(label,t,true);
  }
  var face=Chart(skin.sharedMesh,kinds,anchor);
  var face40=Z30Compiler.FaceEnabled(id)?Z40Recipe.Load(id):null;
  face40?.Bake(face,Size);
  var field=Table(null,"Face",Size,Size,(x,y)=>face[y*Size+x]);
  var pair=string.IsNullOrEmpty(cfg.facePair)?null:Read(cfg.facePair,false,true);
  var caps=Table(cfg.caps,"Caps",64,320,Cap);
  var grade=Table(cfg.grade,"Grade",256,16,Grade);
  var iris=Table(cfg.iris,"Eyes",256,1,Iris);
  var pixels=new Dictionary<Texture,Color[]>();
  int baked=0;
  for(int j=0;j<mats.Length;j++){
   var mat=mats[j];var row=cfg.slots[j];
   void Bind(string key,Texture map)=>mat.SetTexture("_Z30"+key,map);
   if(!string.IsNullOrEmpty(row.d)){
    var d=Read(row.d,true);mat.SetTexture("_MainTex",d);mat.SetTexture("_Shade",d);
   }
   var main=mat.GetTexture("_MainTex")??Texture2D.whiteTexture;
   if(!string.IsNullOrEmpty(row.m))Bind("M",Read(row.m));
   else {
    var t=new Texture2D(128,128,TextureFormat.RGBA32,true,true);
    if(!pixels.TryGetValue(main,out var px))pixels[main]=px=Luma(main);
    int finish=Mathf.RoundToInt(mat.GetVector("_CBZenParams").x);
    var colors=new Color32[px.Length];
    for(int k=0;k<px.Length;k++){
     float y=px[k].grayscale;
     colors[k]=DefaultControl(kinds[j],finish,row,QualitySettings.activeColorSpace==ColorSpace.Linear?Mathf.LinearToGammaSpace(y):y);
    }
    t.SetPixels32(colors);
    Bind("M",Save("Control"+j,t));baked++;
   }
   bool normal=!string.IsNullOrEmpty(row.n);
   Bind("N",normal?Read(row.n):null);Bind("A",row.auxMode!=0?Read(row.a):null);
   if(pair&&kinds[j]==1){
    // Authored RG overrides the old mirrored red channel, never mix both layouts.
    var parameters=mat.GetVector("_CBZenParams");parameters.w=0;mat.SetVector("_CBZenParams",parameters);
    mat.SetTexture("_CBZenSDF",pair);
   }
   if(face40!=null){
    mat.SetVector("_Z40Shape",face40.Shape);
    mat.SetVector("_Z40Detail",face40.Detail);
    mat.SetFloat("_Z40Region",kinds[j]);
   }
   Bind("Face",field);Bind("Caps",caps);Bind("Eyes",iris);Bind("Lut",grade);
   mat.SetVector("_Z30Layer",new Vector4(normal?row.normalStrength:0,row.auxMode,pair?1:0,string.IsNullOrEmpty(cfg.iris)?0:1));
   mat.SetVector("_Z30Mix",cfg.mix);mat.SetVector("_Z30Look",cfg.look);
   EditorUtility.SetDirty(mat);
  }
  Debug.Log($"Z30 BAKE PASS {id} slots={names.Length} generated={baked} maps={registered.Count} pair={(bool)pair}");
 }
}
