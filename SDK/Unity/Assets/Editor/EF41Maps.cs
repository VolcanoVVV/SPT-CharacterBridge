using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using Slot=CBStyleProfile.Slot;
using Look=CBStyleProfile.Look;

// Independent sidecar. Never change a source image or an existing 4.0 table.
public sealed class EF41Maps : ScriptableObject {
 [Serializable] public sealed class Atlas {
  public string key,source;
  public bool alpha,sw;
  public Texture2D mask;
 }
 public Atlas[] atlases;
 public string role,fingerprint;
 public static string PathOf(string id)=>"Assets/Sources/"+id+"/EF41.asset";
 static string Digest(byte[] bytes){
  using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
 }
 static string Key(Slot s){
  if(!s.packed||s.layout!=CBStyleProfile.Layout.HairP)return "";
  var file=AssetDatabase.GetAssetPath(s.packed);
  return File.Exists(file)?Digest(File.ReadAllBytes(file)):"";
 }
 static Texture2D ReadPng(byte[] bytes,string name){
  int Size(int i)=>bytes[i]<<24|bytes[i+1]<<16|bytes[i+2]<<8|bytes[i+3];
  if(bytes.Length<33||Size(16)<4||Size(20)<4||Size(16)>4096||Size(20)>4096)
   throw new InvalidDataException("发图尺寸异常 "+name);
  var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
  if(!t.LoadImage(bytes)||t.isDataSRGB){DestroyImmediate(t);throw new InvalidDataException(name);}
  return t;
 }
 static bool Useful(Color32[] src,bool alpha){
  if(src==null)return false;
  int lo=255,hi=0;
  foreach(var p in src){
   int v=alpha?p.a:p.r;
   lo=Math.Min(lo,v);hi=Math.Max(hi,v);
  }
  return hi-lo>=12;
 }
 // Linear area reduction, with centred interpolation on smaller masks.
 static byte[] Plane(Texture2D t,int w,int h,bool alpha){
  if(!t)return null;
  var data=t.GetPixels32();
  if(!Useful(data,alpha))return null;
  int width=t.width,height=t.height;
  var dst=new byte[w*h];
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
   if(width<w||height<h){
    var c=t.GetPixelBilinear((x+.5f)/w,(y+.5f)/h);
    dst[y*w+x]=(byte)Mathf.RoundToInt(255*(alpha?c.a:c.r));continue;
   }
   int total=0,count=0;
   for(int j=y*height/h;j<(y+1)*height/h;j++)
    for(int i=x*width/w;i<(x+1)*width/w;i++){
     var c=data[j*width+i];total+=alpha?c.a:c.r;count++;
    }
   dst[y*w+x]=(byte)((total+count/2)/count);
  }
  return dst;
 }
 internal static Atlas Compose(string key,string stem,Texture2D d,Texture2D sw){
  var basis=d?d:sw;
  if(!basis)return null;
  if(d&&sw&&d.width*sw.height!=d.height*sw.width)throw new InvalidDataException("D 与 SW 宽高比不符 "+stem);
  int div=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(basis.width,basis.height)/1024f));
  int w=Mathf.Max(1,basis.width/div),h=Mathf.Max(1,basis.height/div);
  var a=Plane(d,w,h,true);var b=Plane(sw,w,h,false);
  if(a==null&&b==null)return null;
  var rg=new byte[w*h*2];
  for(int i=0;i<w*h;i++){rg[2*i]=a==null?(byte)255:a[i];rg[2*i+1]=b==null?(byte)255:b[i];}
  var t=new Texture2D(w,h,TextureFormat.RG16,true,true){name=stem+"_Fringe",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Repeat};
  t.SetPixelData(rg,0);t.Apply(true,true);
  return new Atlas{source=stem,key=key,alpha=a!=null,sw=b!=null,mask=t};
 }
 [MenuItem("CharacterBridge/终末地/4.1 导入发梢与透光遮罩")]
 static void Pick(){
  var p=Selection.activeObject as CBStyleProfile;
  if(!p)throw new InvalidOperationException("请选中 RenderStyle.asset");
  var dir=EditorUtility.OpenFolderPanel("选择原始贴图目录","","");
  if(!string.IsNullOrEmpty(dir))Import(p,dir);
 }
 public static void Batch(){
  string id=Environment.GetEnvironmentVariable("CB_EF40_ROLE")??"";
  if(!Regex.IsMatch(id,"^[A-Za-z][A-Za-z0-9]{1,29}$"))throw new InvalidDataException("CB_EF40_ROLE");
  Import(CBStyleCompiler.Active(id),Environment.GetEnvironmentVariable("CB_EF40_SOURCE"));
 }
 public static void Import(CBStyleProfile p,string dir){
  if(!p||!Regex.IsMatch(p.role??"","^[A-Za-z][A-Za-z0-9]{1,29}$")||!p.style.ef40||!EF25Studio.Active(p.style)||!Directory.Exists(dir))
   throw new InvalidDataException("请先确认 4.0 角色与原图目录");
  string dst=PathOf(p.role);
  var files=Directory.GetFiles(dir,"*.png").OrderBy(f=>f,StringComparer.Ordinal).ToArray();
  var report=new List<string>{"EF41\tatlas-v1\t"+p.role};
  var groups=files.Where(f=>Regex.IsMatch(Path.GetFileName(f),@"^T_actor_.+_hair_\d+_P\.png$",RegexOptions.IgnoreCase))
   .GroupBy(f=>Digest(File.ReadAllBytes(f))).ToDictionary(g=>g.Key,g=>g.ToArray());
  var rows=new List<Atlas>();
  var used=new HashSet<string>();
  try{
   foreach(var s in p.slots.Where(s=>!s.efSkip&&CBEndfield.Classify(s)==CBEndfield.Region.Hair)){
    string key=Key(s);
    if(!groups.TryGetValue(key,out var candidates)||candidates.Length!=1){
     report.Add(s.name+"\t4.0 fallback\t"+key);continue;
    }
    var stem=Path.GetFileNameWithoutExtension(candidates[0]);
    stem=stem.Substring(0,stem.Length-2);
    report.Add(s.name+"\t"+stem+"\t"+key);
    if(!used.Add(key))continue;
    Texture2D Load(string suffix){
     string file=files.SingleOrDefault(f=>string.Equals(Path.GetFileName(f),stem+suffix,StringComparison.OrdinalIgnoreCase));
     if(file==null){report.Add(stem+suffix+"\tmissing");return null;}
     byte[] raw=File.ReadAllBytes(file);
     report.Add(Path.GetFileName(file)+"\t"+Digest(raw));
     var tex=ReadPng(raw,file);tex.wrapMode=TextureWrapMode.Clamp;return tex;
    }
    Texture2D dye=null,sw=null;
    try{
     dye=Load("_D.png");sw=Load("_sw_M.png");
     var row=Compose(key,stem,dye,sw);
     if(row==null){report.Add(stem+"\tflat or missing, keep 4.0");continue;}
     rows.Add(row);
     report.Add($"{stem}\tD.alpha={row.alpha}\tSW={row.sw}\t{row.mask.width}x{row.mask.height} RG16 mips={row.mask.mipmapCount}");
    }finally{if(dye)DestroyImmediate(dye);if(sw)DestroyImmediate(sw);}
   }
   string audit=string.Join("\n",report);
   string fingerprint=Digest(Encoding.UTF8.GetBytes(audit));
   var saved=AssetDatabase.LoadAssetAtPath<EF41Maps>(dst);
   if(File.Exists(dst)){
    if(!saved||saved.fingerprint!=fingerprint||saved.atlases.Length!=rows.Count||saved.atlases.Any(r=>!r.mask))
     throw new IOException("原图或配方已变化，请先在 Unity 中另存并移走 "+dst);
   }else if(rows.Count>0){
    var set=CreateInstance<EF41Maps>();set.role=p.role;set.fingerprint=fingerprint;set.atlases=rows.ToArray();
    AssetDatabase.CreateAsset(set,dst);
    foreach(var row in rows)AssetDatabase.AddObjectToAsset(row.mask,set);
    EditorUtility.SetDirty(set);AssetDatabase.SaveAssetIfDirty(set);
    AssetDatabase.ImportAsset(dst,ImportAssetOptions.ForceSynchronousImport);
   }
   Directory.CreateDirectory("../Audit");File.WriteAllText("../Audit/EF41.tsv",audit);
   Debug.Log($"EF41 MAPS {p.role} atlases={rows.Count}\n"+audit);
  }finally{foreach(var row in rows)if(row.mask&&!AssetDatabase.Contains(row.mask))DestroyImmediate(row.mask);}
 }
 public static void Assign(Material m,CBStyleProfile p,Slot s){
  if(!m.HasProperty("_EF41Mix"))throw new InvalidDataException("请重建 4.1 Shader");
  m.SetVector("_EF41Mix",Vector4.zero);m.SetVector("_EF41Source",Vector4.zero);m.SetTexture("_EF41Mask",null);
  var mix=p.style.ef41Mix;
  for(int i=0;i<4;i++)if(!(mix[i]>=0&&mix[i]<=1))throw new InvalidDataException("4.1 发束参数越界");
  int k=(int)m.GetVector("_EF25Layout").x;
  if(s.efSkip||k!=1&&k!=3||string.IsNullOrEmpty(p.role))return;
  var set=AssetDatabase.LoadAssetAtPath<EF41Maps>(PathOf(p.role));
  if(!set||set.role!=p.role||set.atlases==null)return;
  Atlas Match(Slot slot){
   var key=Key(slot);
   return set.atlases.SingleOrDefault(a=>a.key==key&&a.mask);
  }
  if(k==1){
   if(s.efCast&&s.efProjected&&p.slots.Any(f=>f.efBangs&&!f.efSkip&&Match(f)!=null))
    m.SetVector("_EF41Mix",mix);
   return;
  }
  var row=Match(s);if(row==null)return;
  if(row.mask.isDataSRGB||row.mask.mipmapCount<=1)throw new InvalidDataException("发梢遮罩色彩空间或 mip 错误");
  m.SetTexture("_EF41Mask",row.mask);
  m.SetVector("_EF41Source",new Vector4(row.alpha?1:0,row.sw?1:0,s.efBangs?1:0,1));
  m.SetVector("_EF41Mix",mix);
 }
 public static void Panel(Look v){
  v.ef41=v.ef40&&EditorGUILayout.Toggle("4.1 刘海与发梢",v.ef41);
  if(!v.ef41)return;
  var labels=new[]{"发束透光","发梢与轮廓","柔化高光","接触与投影"};
  for(int i=0;i<4;i++)v.ef41Mix[i]=EditorGUILayout.Slider(labels[i],v.ef41Mix[i],0,1);
 }
}
