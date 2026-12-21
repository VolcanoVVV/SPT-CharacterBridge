using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Batch entry points for the first art pass of a new SDK project.
// Existing RenderStyle assets stay under control of the material editor.
public static class CBFirstLook {
 [Serializable] internal sealed class Entry {
  public int index;
  public string name,part,zone,region,note,baseMap,packedMap,normalMap,layout;
  public bool efBangs,efSkip;
  public bool ef50Split,ef50Sdf;
  public string ef50Layer,ef50Mask,ef50Highlight;
  public string efFinish;
  public bool waveBangs,waveExclude,bakeRegion;
  public bool bakeFace,separateSclera,usePacked,useNormal,positiveY,checkedSlot;
 }
 [Serializable] sealed class Plan {
  public string role,preset;
  public int generation;
  public bool sceneLight=true,tuneWave,wave25,ef25,ef26,ef27,ef28,ef30,ef31,ef40,ef41,ef42,ef43;
  public bool efLegacyRain,wave25Studio;
  public bool ef50;
  public Vector4 ef50Mix=Vector4.one;
  public string rainModule="Recipe",lightModule="StyleV2";
  public Vector4 ef43Hair=new Vector4(.84f,.82f,.77f,.58f);
  public Vector4 ef42Mix=Vector4.one;
  public Vector4 ef41Mix=Vector4.one;
  public Vector4 ef40Mix=Vector4.one;
  public Vector4 waveAnchor,efAnchor;
  public float waveMix=.92f,coolFill=1,midTone=.96f,shadeDepth=.8f,noseHeight=-.735f,softness=.079f;
  public string[] choices,parts,zones,regions,layouts,efFinishes;
  public Entry[] slots;
 }
 const string Folder="../FirstLook";
 const string FileName=Folder+"/Plan.json";
 const string Stamp=Folder+"/Preview.sha256";
 static CharacterRecipe Recipe(){
  string id=Environment.GetEnvironmentVariable("CB_ROLE");
  if(string.IsNullOrEmpty(id)||!System.Text.RegularExpressions.Regex.IsMatch(id,@"^[A-Za-z][A-Za-z0-9]{1,29}$"))
   throw new InvalidDataException("请设 CB_ROLE 为本次构建的角色编号");
  var r=AssetDatabase.LoadAssetAtPath<CharacterRecipe>("Assets/Recipes/"+id+"/Recipe.asset");
  if(!r||r.rig==null||r.rig.id!=id||!CBStyleAssets.Avatar(r))throw new InvalidDataException("请先完成该角色的 Build");
  if(File.Exists(CBStyleCompiler.ProfilePath(id)))throw new InvalidOperationException("已存在 RenderStyle.asset，请使用材质工作室调整，保留现有风格。");
  return r;
 }
 static CBStyleProfile Scan(CharacterRecipe r)=>CBStyleAssets.Scan(r,null,AssetDatabase.LoadAssetAtPath<DefaultAsset>("Assets/Sources/"+r.rig.id));
 static string PathOf(Texture2D image)=>image?AssetDatabase.GetAssetPath(image):"";
 static T Value<T>(string text) where T:struct{
  if(!Enum.GetNames(typeof(T)).Contains(text))throw new InvalidDataException(typeof(T).Name+" 无效 "+text);
  return (T)Enum.Parse(typeof(T),text);
 }
 public static void Compare(){
  string id=Environment.GetEnvironmentVariable("CB_ROLE");
  if(string.IsNullOrEmpty(id)||!System.Text.RegularExpressions.Regex.IsMatch(id,@"^[A-Za-z][A-Za-z0-9]{1,29}$"))throw new InvalidDataException("角色编号无效");
  var r=AssetDatabase.LoadAssetAtPath<CharacterRecipe>("Assets/Recipes/"+id+"/Recipe.asset");
  var saved=CBStyleCompiler.Active(id);
  if(!r||!saved)throw new InvalidDataException("请先选择并启用材质工作室风格");
  var old=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(CBGameShader.ProfileBackup(id));
  bool useSnapshot=CBGameShader.Key(saved.style)!=null&&old&&old.style.name==saved.style.name;
  var dir="../FirstLook/"+id+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
  Directory.CreateDirectory(dir);
  for(int gen=1;gen<=2;gen++){
   var p=UnityEngine.Object.Instantiate(gen==1&&useSnapshot?old:saved);
   try{
    CBStyleCompiler.Validate(p,r.surfaces.Select(s=>s.slot).ToArray());
    p.style=CBGameShader.Set(p.style,gen==2?CBGameShader.Generation.Second:CBGameShader.Generation.Legacy);
    if(gen==1)foreach(var slot in p.slots)if(slot.layout==CBStyleProfile.Layout.FacePair){
     slot.packed=null;slot.layout=CBStyleProfile.Layout.None;
    }
    CBStyleCompiler.Prepare("Preview",true,p.style);
    void Take(string name,int light,int yaw,int crop){
     var frame=ToonPreview.Render(r,yaw,crop,0,studio:p,testLight:light,wave:gen==2&&(p.style.wave25||EF25Studio.Active(p.style))?new CBWave25Preview():null);
     try{File.WriteAllBytes(dir+"/"+name+"-v"+gen+".png",frame.EncodeToPNG());}
     finally{UnityEngine.Object.DestroyImmediate(frame);}
    }
    Take("Studio",4,0,0);Take("Day",5,0,1);Take("Side",1,30,1);Take("Night",7,0,1);
   }finally{UnityEngine.Object.DestroyImmediate(p);}
  }
  Debug.Log("FIRSTLOOK COMPARE "+id+" "+Path.GetFullPath(dir)+" legacySnapshot="+useSnapshot);
 }
 public static void Inspect(){
  var r=Recipe();
  if(File.Exists(FileName))throw new IOException("已保留 FirstLook/Plan.json。重新扫描前请将原计划移到备份目录。");
  var draft=Scan(r);
  try{
   CBGameShader.SuggestSlots(draft);
   var plan=new Plan{
    role=r.rig.id,generation=2,preset="",choices=CBStyleProfile.Presets.Select(x=>x.name).ToArray(),
    efFinishes=Enum.GetNames(typeof(EF25Studio.Finish)),parts=Enum.GetNames(typeof(CBStyleProfile.Part)),zones=Enum.GetNames(typeof(CBArtInk.Zone)),
    regions=Enum.GetNames(typeof(CBEndfield.Region)),layouts=Enum.GetNames(typeof(CBStyleProfile.Layout)),
    slots=draft.slots.Select((s,i)=>new Entry{index=i,name=s.name,part=s.part.ToString(),zone=s.inkZone.ToString(),
     region=s.endfieldRegion.ToString(),layout=s.layout.ToString(),positiveY=s.positiveY,
     note=s.note,baseMap=PathOf(s.color),packedMap=PathOf(s.packed),normalMap=PathOf(s.normal)}).ToArray()
   };
   Directory.CreateDirectory(Folder);
   File.WriteAllText(FileName,JsonUtility.ToJson(plan,true));
   Debug.Log($"FIRSTLOOK INSPECT {plan.role} slots={plan.slots.Length}");
  }finally{UnityEngine.Object.DestroyImmediate(draft);}
 }
 public static void Import40()=>Run(false,true);
 public static void Preview()=>Run(false);
 public static void Publish()=>Run(true);
 static string Digest(CharacterRecipe r,string text){
  var plan=JsonUtility.FromJson<Plan>(text);
  var key="host-1/ef50-r1:"+text+"\n"+AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(r))+"\n"+
   AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(CBStyleAssets.Avatar(r)));
  if(plan.generation==2&&plan.preset=="混合光照/明日方舟：终末地"){
   key+="\n"+AssetDatabase.GetAssetDependencyHash(EF40Maps.PathOf(r.rig.id));
   key+="\n"+AssetDatabase.GetAssetDependencyHash(EF41Maps.PathOf(r.rig.id));
   if(plan.ef50)foreach(var e in plan.slots)
    foreach(var path in new[]{e.ef50Mask,e.ef50Highlight})
     if(!string.IsNullOrEmpty(path))key+="\n"+AssetDatabase.GetAssetDependencyHash(path);
  }
  using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key)));
 }
 // Resolve all sources before baking any receivers. A plan fails atomically before Publish.
 internal static void BakeWave(CBStyleProfile draft,Entry[] entries,SkinnedMeshRenderer sm,Vector4 anchor){
  var v=draft.style;
  if(CBGameShader.Key(v)!="WutheringWaves")throw new InvalidDataException("wave25 仅供第二代鸣潮使用");
  if(anchor.w<0||float.IsNaN(anchor.sqrMagnitude)||float.IsInfinity(anchor.sqrMagnitude))
   throw new InvalidDataException("waveAnchor 应是双眼中点和半眼距，自动识别请四项填零");
  for(int i=0;i<entries.Length;i++){
   var e=entries[i];var slot=draft.slots[i];var p=slot.part;
   if((e.waveExclude&&(e.waveBangs||e.bakeFace||e.bakeRegion))||
      (e.waveBangs&&p!=CBStyleProfile.Part.Hair)||
      (e.bakeFace&&(p!=CBStyleProfile.Part.Face||e.usePacked))||
      (e.bakeRegion&&p!=CBStyleProfile.Part.Hair&&p!=CBStyleProfile.Part.Skin&&
       p!=CBStyleProfile.Part.Cloth&&p!=CBStyleProfile.Part.Metal))
    throw new InvalidDataException("鸣潮 2.5 分区与烘焙选项冲突 "+i+" "+slot.name);
   slot.waveBangs=e.waveBangs;slot.waveExclude=e.waveExclude;
  }
  if(entries.Any(e=>e.waveBangs)&&!entries.Any(e=>e.bakeFace))
   throw new InvalidDataException("使用刘海投影源时请指定 bakeFace 接收槽");
  v.wave25=true;v.waveAnchor=anchor;CBWave25Studio.Palette(v);
  for(int i=0;i<entries.Length;i++)
   if(entries[i].bakeFace||entries[i].bakeRegion)CBWave25Studio.BakeMesh(sm,draft,i);
 }
 static void Run(bool publish,bool import40=false){
  var r=Recipe();
  var text=File.ReadAllText(FileName);
  var plan=JsonUtility.FromJson<Plan>(text);
  if(plan.ef50)plan.ef43=true;
  var style=CBStyleProfile.Presets.SingleOrDefault(x=>x.name==plan.preset);
  if(plan.role!=r.rig.id||style==null||plan.slots==null||plan.slots.Length!=r.surfaces.Length)
   throw new InvalidDataException("请核对角色、预设全名和材质槽数");
  var draft=Scan(r);
  try{
   if(plan.generation<0||plan.generation>2)throw new InvalidDataException("generation 应为 1 或 2");
   if(style.endfield&&plan.generation!=2)throw new InvalidDataException("终末地需要 generation=2");
   draft.style=CBGameShader.Set(style,plan.generation==2?CBGameShader.Generation.Second:CBGameShader.Generation.Legacy);draft.style.sceneLight=plan.sceneLight;
   if(!string.IsNullOrEmpty(plan.rainModule))draft.style.rainModule=Value<CBRenderModules.Rain>(plan.rainModule);
   if(!string.IsNullOrEmpty(plan.lightModule))draft.style.lightModule=Value<CBRenderModules.Light>(plan.lightModule);
   if(plan.wave25Studio){CBRenderModules.Wave25(draft.style);plan.wave25=true;}
   if(plan.ef50&&CBGameShader.Key(draft.style)!="Endfield")throw new InvalidDataException("5.0 仅适用于二代终末地");
   if(CBGameShader.Key(draft.style)=="Endfield"){
    draft.style.ef50=plan.ef50;
    draft.style.ef50Mix=text.Contains("\"ef50Mix\"")?plan.ef50Mix:Vector4.one;
    if(!plan.ef43&&(plan.ef25||plan.ef26||plan.ef27||plan.ef28||plan.ef30||plan.ef31||plan.ef40||plan.ef41||plan.ef42))
     throw new InvalidDataException("已停止 4.2 及更早版本发布，请复查贴图并设置 ef43。");
    plan.ef25=plan.ef26=plan.ef27=plan.ef28=plan.ef30=plan.ef31=plan.ef40=plan.ef41=plan.ef42=plan.ef43=true;
   }
   if(plan.ef42&&!plan.ef41)throw new InvalidDataException("4.2 需要 4.1");
   if(plan.ef41&&!plan.ef40)throw new InvalidDataException("终末地 4.1 需要 4.0");
   if(plan.ef40&&(!plan.ef31||!plan.ef25))throw new InvalidDataException("终末地 4.0 需要 3.1");
   if(plan.ef31&&!plan.ef30)throw new InvalidDataException("终末地 3.1 需要 ef30");
   if(plan.ef30&&!plan.ef28)throw new InvalidDataException("终末地 3.0 需要 ef28");
   if(plan.ef28&&!plan.ef27)throw new InvalidDataException("皮肤 2.8 需要 ef27");
   if(plan.ef27&&!plan.ef26)throw new InvalidDataException("环境与接触 2.7 需要 ef26");
   if(plan.ef26&&!plan.ef25)throw new InvalidDataException("半写实 2.6 需要同时开启 ef25 控制图");
   if(plan.ef25){
    if(plan.wave25||plan.tuneWave||CBGameShader.Key(draft.style)!="Endfield")throw new InvalidDataException("ef25 仅适用于第二代终末地");
    draft.style.ef25=true;draft.style.ef26=plan.ef26;draft.style.ef27=plan.ef27;draft.style.ef28=plan.ef28;draft.style.ef30=plan.ef30;draft.style.ef31=plan.ef31;draft.style.ef43=plan.ef43;draft.style.efLegacyRain=plan.efLegacyRain;draft.style.ef43Hair=text.Contains("\"ef43Hair\"")?plan.ef43Hair:new Vector4(.84f,.82f,.77f,.58f);draft.style.ef42=plan.ef42;draft.style.ef42Mix=text.Contains("\"ef42Mix\"")?plan.ef42Mix:Vector4.one;draft.style.ef41=plan.ef41;draft.style.ef41Mix=text.Contains("\"ef41Mix\"")?plan.ef41Mix:Vector4.one;draft.style.ef40=plan.ef40;draft.style.ef40Mix=text.Contains("\"ef40Mix\"")?plan.ef40Mix:Vector4.one;draft.style.efAnchor=plan.efAnchor;draft.style.efControls=true;EF25Studio.Tables(draft.style);
   }
   CBRenderModules.Resolve(draft.style);
   if(plan.tuneWave){
    if(!draft.style.waveFace||!(plan.waveMix>=0&&plan.waveMix<=1&&plan.coolFill>=0&&plan.coolFill<=1.5f&&
     plan.midTone>=.65f&&plan.midTone<=1.15f&&plan.shadeDepth>=0&&plan.shadeDepth<=1.5f&&
     plan.noseHeight>=-1.5f&&plan.noseHeight<=-.1f&&plan.softness>=.015f&&plan.softness<=.32f))
     throw new InvalidDataException("请确认启用鸣潮面部的预设与参数范围");
    draft.style.waveTone=new Vector4(plan.waveMix,plan.coolFill,plan.midTone,plan.shadeDepth);
    draft.style.waveNose=plan.noseHeight;draft.style.waveSoftness=plan.softness;
   }
   for(int i=0;i<draft.slots.Length;i++){
    var e=plan.slots[i];var s=draft.slots[i];
    if(e==null||e.index!=i||e.name!=s.name||!e.checkedSlot||e.baseMap!=PathOf(s.color)||e.packedMap!=PathOf(s.packed)||e.normalMap!=PathOf(s.normal))
     throw new InvalidDataException($"请核对第 {i} 槽 {s.name} 的名称、贴图和 checkedSlot");
    s.part=Value<CBStyleProfile.Part>(e.part);s.inkZone=Value<CBArtInk.Zone>(e.zone);
    s.endfieldRegion=Value<CBEndfield.Region>(e.region);s.separateSclera=e.separateSclera;
    if(e.separateSclera&&s.part!=CBStyleProfile.Part.Eye)throw new InvalidDataException("独立眼白须指定 Eye "+s.name);
    s.layout=Value<CBStyleProfile.Layout>(e.layout);
    if(e.usePacked&&(!s.packed||s.layout==CBStyleProfile.Layout.None))throw new InvalidDataException("通道图或解码缺失 "+s.name);
    if(!e.usePacked){s.packed=null;s.layout=CBStyleProfile.Layout.None;}
    if(e.useNormal&&!s.normal)throw new InvalidDataException("法线图缺失 "+s.name);
    if(!e.useNormal)s.normal=null;
    s.positiveY=e.positiveY;
    if(plan.ef25){
     if(e.waveBangs||e.waveExclude||e.efSkip&&(e.bakeFace||e.bakeRegion)||e.efBangs&&(e.efSkip||CBEndfield.Classify(s)!=CBEndfield.Region.Hair))
      throw new InvalidDataException("请核对终末地前发设置 "+s.name);
     s.efBangs=e.efBangs;s.efSkip=e.efSkip;
     if(plan.ef50){
      Texture2D DataMap(string path){
       if(string.IsNullOrEmpty(path))return null;
       if(!path.StartsWith("Assets/",StringComparison.Ordinal)||path.Contains(".."))throw new InvalidDataException(path);
       var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
       if(!tex)throw new InvalidDataException("5.0 贴图缺失 "+path);
       return tex;
      }
      s.ef50Split=e.ef50Split;s.ef50Sdf=e.ef50Sdf;
      s.ef50Mask=DataMap(e.ef50Mask);s.ef50Highlight=DataMap(e.ef50Highlight);
      if(!string.IsNullOrEmpty(e.ef50Layer))s.ef50Layer=Value<EF50Studio.Layer>(e.ef50Layer);
     }
     if(!string.IsNullOrEmpty(e.efFinish))s.efFinish=Value<EF25Studio.Finish>(e.efFinish);
    }else if(!plan.wave25){
     if(e.waveExclude||e.waveBangs||e.bakeRegion)throw new InvalidDataException("请在计划中启用 wave25");
     if(e.bakeFace)CBGameMaps.Assign(r,draft,i);
    }
   }
   if(plan.ef25){
    var sm=CBStyleAssets.Avatar(r).GetComponentInChildren<SkinnedMeshRenderer>(true);
    if(plan.slots.Any(o=>o.efBangs)&&!plan.slots.Any(o=>o.bakeFace&&!o.efSkip))throw new InvalidDataException("刘海投影需要指定 bakeFace 接收槽");
    for(int j=0;j<draft.slots.Length;j++){
     var slot=draft.slots[j];var e=plan.slots[j];
     if(e.bakeFace&&CBEndfield.Classify(slot)!=CBEndfield.Region.Face)throw new InvalidDataException("请指定脸部接收槽 "+slot.name);
     if((e.bakeRegion||e.bakeFace)&&!e.efSkip)EF25Studio.Bake(sm,draft,j);
    }
   }
   if(import40){
    if(!plan.ef40)throw new InvalidDataException("请先在计划中启用 ef40");
    EF40Maps.Import(draft,Environment.GetEnvironmentVariable("CB_EF40_SOURCE"));
    if(plan.ef41)EF41Maps.Import(draft,Environment.GetEnvironmentVariable("CB_EF40_SOURCE"));
    return;
   }
   if(plan.wave25)BakeWave(draft,plan.slots,CBStyleAssets.Avatar(r).GetComponentInChildren<SkinnedMeshRenderer>(true),plan.waveAnchor);
   if(publish){
    if(!File.Exists(Stamp)||File.ReadAllText(Stamp)!=Digest(r,text))throw new InvalidOperationException("请对最新计划和角色重新 Preview");
    CBStyleAssets.Publish(r,draft);
    if(!CBStyleCompiler.Active(r.rig.id))throw new InvalidOperationException("风格未生效");
    Debug.Log($"FIRSTLOOK PUBLISH {plan.role} {plan.preset}");
    return;
   }
   File.WriteAllText(Stamp,"");
   CBStyleCompiler.Prepare("Preview",true,draft.style);
   void Shot(string key,float yaw,int crop,int light,int rain=0){
    var pic=ToonPreview.Render(r,yaw,crop,rain,studio:draft,testLight:light,wave:plan.ef25||plan.wave25?new CBWave25Preview():null);
    try{File.WriteAllBytes(Folder+"/"+key+".png",pic.EncodeToPNG());}
    finally{UnityEngine.Object.DestroyImmediate(pic);}
   }
   Shot("01-Studio",0,0,4);Shot("02-Face",0,1,4);
   Shot("03-Day",0,0,5);Shot("04-DayFace",0,1,5);
   Shot("05-Indoor",0,1,6);Shot("06-Night",0,1,7);
   Shot("07-Left",30,1,1);Shot("08-Right",-30,1,2);
   Shot("09-Profile",60,1,5);Shot("10-Back",180,0,5);
   Shot("11-Wet",0,0,5,100);Shot("12-Cool",0,1,3);
   File.WriteAllText(Stamp,Digest(r,text));
   Debug.Log($"FIRSTLOOK PREVIEW {plan.role} {plan.preset} images=12");
  }finally{UnityEngine.Object.DestroyImmediate(draft);}
 }
}
