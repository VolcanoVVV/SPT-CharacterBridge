using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Editor only. The player gets texture references on the appropriate materials.
public sealed class EF40Maps : ScriptableObject {
 public string role, fingerprint;
 public string[] clothHashes;
 public Texture2D clothRD,clothRS,skinRD,faceRD,skinLUT,hairRD,hairRS,hairST,lip,eye,fur;
 public static string PathOf(string id)=>"Assets/Sources/"+id+"/EF40.asset";
 static string Hash(string path){
  using(var sha=SHA256.Create())using(var s=File.OpenRead(path))
   return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","").ToLowerInvariant();
 }
 static string Key(Texture2D t){
  string path=AssetDatabase.GetAssetPath(t);
  return t&&File.Exists(path)&&path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)?Hash(path):"";
 }
 [MenuItem("CharacterBridge/终末地/4.0 从原始贴图建立资源表")]
 static void SelectFolder(){
  var p=Selection.activeObject as CBStyleProfile;
  if(!p)throw new InvalidOperationException("请选中 RenderStyle.asset");
  var dir=EditorUtility.OpenFolderPanel("选择原始贴图目录","","");
  if(!string.IsNullOrEmpty(dir))Import(p,dir);
 }
 public static void Batch(){
  var id=Environment.GetEnvironmentVariable("CB_EF40_ROLE")??"";
  if(!Regex.IsMatch(id,"^[A-Za-z][A-Za-z0-9]{1,29}$"))throw new InvalidDataException("CB_EF40_ROLE");
  Import(CBStyleCompiler.Active(id),Environment.GetEnvironmentVariable("CB_EF40_SOURCE"));
 }
 public static void Import(CBStyleProfile p,string dir){
  if(!p||!Regex.IsMatch(p.role??"","^[A-Za-z][A-Za-z0-9]{1,29}$")||!p.style.ef31||!EF25Studio.Active(p.style)||!Directory.Exists(dir))
   throw new InvalidDataException("需要已校验的 3.1 配方和原始贴图目录");
  string dst=PathOf(p.role);
  if(!AssetDatabase.IsValidFolder(Path.GetDirectoryName(dst).Replace('\\','/')))throw new DirectoryNotFoundException(dst);
  var files=Directory.GetFiles(dir,"*.png").OrderBy(f=>f,StringComparer.Ordinal).ToArray();
  var hashes=files.ToDictionary(f=>f,Hash);
  var report=new List<string>();
  var origin=new HashSet<string>(p.slots.SelectMany(s=>new[]{Key(s.packed),Key(s.color)}).Where(h=>h!=""));
  string Stem(string f)=>Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
  var actors=files.Where(f=>origin.Contains(hashes[f])).Select(f=>Regex.Match(Stem(f),@"^t_actor_(?!common_)(.+?)_(?:hair|face|cloth|body|iris)_\d+_[dp]$"))
   .Where(m=>m.Success).Select(m=>m.Groups[1].Value).Distinct().ToArray();
  string actor=actors.Length==1?actors[0]:"";
  var set=CreateInstance<EF40Maps>();set.role=p.role;
  set.clothHashes=files.Where(f=>actor!=""&&Regex.IsMatch(Stem(f),"^t_actor_"+Regex.Escape(actor)+@"_cloth_\d+_p$")&&origin.Contains(hashes[f])).Select(f=>hashes[f]).Distinct().ToArray();
  var cache=new Dictionary<string,Texture2D>();
  Texture2D Pick(string slot,string pattern,int w,int h,bool tile=false){
   var found=files.Where(f=>Regex.IsMatch(Stem(f),"^t_actor_"+pattern+"$")).GroupBy(f=>hashes[f]).Select(g=>g.First()).ToArray();
   if(found.Length!=1){report.Add(slot+"\t回退 3.1\t候选数 "+found.Length);return null;}
   string src=found[0],hash=hashes[src];
   report.Add(slot+"\t"+Path.GetFileName(src)+"\t"+hash);
   string key=hash+(tile?"-tile":"-lut");
   if(cache.TryGetValue(key,out var cached))return cached;
   var raw=File.ReadAllBytes(src);
   using(var sha=SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(raw)).Replace("-","").ToLowerInvariant()!=hash)throw new IOException("原始贴图已变化 "+src);
   int Size(int i)=>raw[i]<<24|raw[i+1]<<16|raw[i+2]<<8|raw[i+3];
   if(raw.Length<33||Size(16)!=w||Size(20)!=h||h==1&&raw[25]!=6)throw new InvalidDataException("贴图规格或 Ramp Alpha 不匹配 "+src);
   var t=new Texture2D(2,2,TextureFormat.RGBA32,tile,true);
   if(!t.LoadImage(raw)||t.width!=w||t.height!=h||t.isDataSRGB)throw new InvalidDataException(src);
   t.name=Path.GetFileNameWithoutExtension(src);
   t.wrapMode=tile?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
   t.filterMode=FilterMode.Bilinear;
   t.Apply(tile,true);cache.Add(key,t);
   return t;
  }
  set.clothRD=Pick("clothRD","common_cloth_04_rd",256,1);
  set.clothRS=Pick("clothRS","common_cloth_04_rs",256,256);
  set.skinRD=Pick("bodyRD","common_body_01_rd",256,1);
  set.faceRD=Pick("faceRD","common_face_01_rd",256,1);
  set.skinLUT=Pick("skinLUT","common_femaleskincolor02_lut_d",1024,32);
  set.hairRD=Pick("hairRD",@"common_hair_\d+_rd",256,1);
  set.hairRS=Pick("hairRS",@"common_hair_\d+_rs",256,256);
  set.lip=Pick("lip","common_face_01_hl_m",512,512,true);
  set.eye=Pick("eye","common_eyeshadow_01_m",32,32);
  if(actor!=""){
   set.hairST=Pick("hairST",Regex.Escape(actor)+"_hair_01_st",512,512,true);
   set.fur=Pick("fur",Regex.Escape(actor)+"_fur_01_m",512,512,true);
  }else report.Add("归属不明或混用多套图集，保留旧通道，不自动指定 ST 与绒毛图");
  foreach(var s in p.slots.Where(s=>s.packed)){
   var h=Key(s.packed);
   report.Add(s.name+"\t"+(set.IsP(s)?"Endfield P":s.layout.ToString())+"\t"+h);
  }
  foreach(var f in files)report.Add("原图\t"+Path.GetFileName(f)+"\t"+hashes[f]);
  string audit=string.Join("\n",report);
  using(var sha=SHA256.Create())set.fingerprint=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(audit)));
  var existing=AssetDatabase.LoadAssetAtPath<EF40Maps>(dst);
  if(File.Exists(dst)){
   if(!existing||existing.fingerprint!=set.fingerprint)throw new IOException("检测到资源变化，请先在 Unity 中备份并移走 "+dst);
   foreach(var tex in cache.Values)DestroyImmediate(tex);
   DestroyImmediate(set);
  }else{
   AssetDatabase.CreateAsset(set,dst);
   foreach(var tex in cache.Values)AssetDatabase.AddObjectToAsset(tex,set);
   EditorUtility.SetDirty(set);AssetDatabase.SaveAssetIfDirty(set);
   AssetDatabase.ImportAsset(dst,ImportAssetOptions.ForceSynchronousImport);
  }
  Directory.CreateDirectory("../Audit");
  File.WriteAllText("../Audit/EF40.tsv",audit);
  Debug.Log("EF40 "+p.role+" source="+actor+" unique="+cache.Count+" verified P="+p.slots.Count((existing?existing:set).IsP));
 }
 bool IsP(CBStyleProfile.Slot s)=>s.layout==CBStyleProfile.Layout.Mask&&s.packed&&clothHashes.Contains(Key(s.packed));
 public static void Assign(Material m,CBStyleProfile p,CBStyleProfile.Slot s){
  var v=p.style;
  if(!m.HasProperty("_EF40Mix"))throw new InvalidDataException("需要重建终末地 4.0 Shader");
  var set=string.IsNullOrEmpty(p.role)?null:AssetDatabase.LoadAssetAtPath<EF40Maps>(PathOf(p.role));
  for(int j=0;j<4;j++)if(!(v.ef40Mix[j]>=0&&v.ef40Mix[j]<=1))throw new InvalidDataException("4.0 参数越界");
  m.SetVector("_EF40Flags",Vector4.zero);m.SetVector("_EF40Mix",Vector4.zero);
  if(!set||s.efSkip){
   if(!set&&p.slots.Length>0&&p.slots[0]==s)Debug.LogWarning("未找到终末地 4.0 资源表，保留 3.1 渲染 "+p.role);
   return;
  }
  if(set.role!=p.role)throw new InvalidDataException("贴图资源表与配方不一致");
  int region=Mathf.RoundToInt(m.GetVector("_EF25Layout").x);
  bool cloth=(region==6||region==7)&&set.IsP(s);
  bool face=region==1,skin=region==2,hair=region==3;
  var rd=cloth?set.clothRD:hair?set.hairRD:face?set.faceRD:skin?set.skinRD:null;
  var rs=cloth?set.clothRS:hair?set.hairRS:null;
  var detail=hair?set.hairST:face?set.lip:region==4?set.eye:null;
  var lut=(skin||face)?set.skinLUT:null;
  var fur=hair||region==8?set.fur:null;
  m.SetTexture("_EF40RD",rd);m.SetTexture("_EF40RS",rs);m.SetTexture("_EF40Detail",detail);
  m.SetTexture("_EF40LUT",lut);m.SetTexture("_EF40Fur",fur);
  var mix=v.ef40Mix;
  if(!cloth||!rd||!rs)mix.x=0;
  if(!rd||!skin&&!face)mix.y=0;
  if(!(hair&&rd&&rs||region==4&&detail))mix.z=0;
  if(!fur)mix.w=0;
  m.SetVector("_EF40Flags",new Vector4(cloth?1:0,detail?1:0,lut?1:0,fur?1:0));
  m.SetVector("_EF40Mix",mix);
 }
 public static void Panel(CBStyleProfile.Look v){
  v.ef40=v.ef31&&EditorGUILayout.Toggle("4.0 原始资源着色",v.ef40);
  if(!v.ef40)return;
  var names=new[]{"工业材质","皮肤与脸部","发束与虹膜","绒毛层次"};
  for(int i=0;i<4;i++)v.ef40Mix[i]=EditorGUILayout.Slider(names[i],v.ef40Mix[i],0,1);
 }
}
