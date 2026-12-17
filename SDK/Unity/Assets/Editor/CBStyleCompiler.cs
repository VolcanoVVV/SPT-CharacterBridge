using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CharacterBridge;
using Part=CBStyleProfile.Part;

// Editor only. Synthesise a self-contained API 2 pair from the existing pass templates.
// No pass indices, client-side keywords, or shader bundle dependency changes.
public static class CBStyleCompiler {
 const string Root="Assets/CBGenerated/";
 public static string ProfilePath(string id)=>"Assets/Recipes/"+id+"/RenderStyle.asset";
 public static CBStyleProfile Active(string id){
  var p=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(ProfilePath(id));
  if(!p||!p.enabledForBuild)return null;
  if(p.role!=id||p.style==null||string.IsNullOrEmpty(p.style.name))throw new InvalidDataException("渲染风格文件与角色不符或缺少预设，请重新保存。角色 "+id);
  return p;
 }
 static string Folder(string id){
  if(string.IsNullOrEmpty(id)||!id.All(char.IsLetterOrDigit))throw new InvalidDataException("角色编号只能使用字母和数字");
  return Root+"Roles/"+id+"/";
 }
 public static string ShaderPath(string id,string file)=>Folder(id)+file+".shader";
 static string DraftFolder(CBStyleProfile.Look style){
  var key=CBGameShader.Key(style);
  return Root+"Draft/"+(key==null?"":"Gen2/"+key+(style.sceneLight?"/":"-Unlit/"));
 }
 static string Draft(string file,CBStyleProfile.Look style)=>DraftFolder(style)+file+".shader";
 public static string Settings(string id){
  var original=RoleSettings.PathFor(id);
  if(File.Exists(original)||!Active(id))return original;
  var path=Folder(id)+"RoleSettings.json";
  Write(path,"{\"version\":1,\"label\":\""+id+"\",\"controls\":[]}");
  return path;
 }
 static void Write(string path,string text){
  if(File.Exists(path)&&File.ReadAllText(path)==text)return;
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  File.WriteAllText(path,text);
  AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
 }
 const string Properties=@"
  _CBWaveTone (""鸣潮色调、冷光、曝光和暗面"",Vector)=(0,1,.96,.8)
  _CBLightShape (""色带、阈值、连续性和包裹度"",Vector)=(.1,0,.3,.25)
  _CBFinishShape (""光泽、指数、边缘光和发丝"",Vector)=(.15,32,.05,.55)
  _CBChroma (""饱和度、对比度、曝光和自发光"",Vector)=(1,1,1,1)
  _CBShadowColor (""阴影颜色与混合量"",Vector)=(.8,.75,.84,.5)
  _CBPaintMode (""着色模型、眼睛"",Vector)=(0,0,0,0)
  _CBMapOptions (""排列、自发光、色带和法线Y"",Vector)=(0,0,0,-1)
  _CBPart (""脸部、头发、金属和皮肤"",Vector)=(0,0,0,0)
  _CBPacked (""表面数据"",2D)=""white""{}
  _CBEmission (""自发光"",2D)=""black""{}
  _CBRamp (""横向明暗色带"",2D)=""white""{}
";
 internal static string ShaderSource(string file,string prefix,bool draft,CBStyleProfile.Look style){
   var text=File.ReadAllText("Assets/"+file+".shader");
   bool legacyDraft=draft&&CBGameShader.Key(style)==null;
   bool ef=legacyDraft||style?.endfield==true;
   text=text.Replace("Shader \"CharacterBridge/","Shader \""+prefix)
    .Replace("Properties {","Properties {"+Properties+(ef?CBEndfield.Properties:""));
   bool scene=file=="Portrait"&&(legacyDraft||style?.sceneLight==true);
   if(draft)text=text.Replace("Properties {","Properties {\n [HideInInspector] _CBRigAxis (\"Rig axis\",Vector)=(0,0,0,0)\n [HideInInspector] _CBRigCurve (\"Rig curve\",Vector)=(0,0,0,0)\n [HideInInspector] _CBTestSky (\"Sky\",Vector)=(.042,.105,.201,0)\n [HideInInspector] _CBTestFloor (\"Bounce\",Vector)=(.042,.105,.201,0)\n [HideInInspector] _CBTestSun (\"Sun\",Vector)=(1,1,1,0)\n [HideInInspector] _CBLampTest (\"Test\",Vector)=(0,0,0,0)\n [HideInInspector] _CBLampColor (\"Test color\",Vector)=(0,0,0,0)\n");
   if(CBGameShader.Key(style)!=null){
    int sub=text.IndexOf("SubShader",StringComparison.Ordinal);
    int tags=text.IndexOf("Tags",sub,StringComparison.Ordinal);
    int brace=text.IndexOf('{',tags);
    if(brace<0)throw new InvalidDataException("未找到子着色器标签");
    text=text.Insert(brace+1," \"CBGameShader\"=\""+CBGameShader.Key(style)+"\" \"CBShaderGeneration\"=\"2\" ");
   }
   if(file=="Portrait"&&!draft){
    if(!text.Contains("\"CBComposite\"="))throw new InvalidDataException("Missing portrait composite tag");
    if(!scene)text=text.Replace("\"CBSceneResponse\"=\"2\"","\"CBSceneResponse\"=\"0\"");
    var tags="\"CBLightRig\"=\"1\" "+(scene?"\"CBEnvironment\"=\"1\" ":"");
    text=text.Replace("\"CBComposite\"=",tags+"\"CBComposite\"=");
   }
   foreach(string include in new[]{"Palette","PortraitSurface","ActorShadows","WaterFilm","SilkFiber","Hosiery"}){
    string enable=include=="Palette"||include=="PortraitSurface"?"#define CB_STUDIO_RENDER 1\n":"";
    if(enable.Length>0)enable+=CBGameShader.Tag(style);
    if(enable.Length>0 && (legacyDraft || style!=null && style.technique!=CBStyleProfile.Look.Technique.Standard))
     {
      enable+="#define CB_DIRECTED_PAINT 1\n";
      if(legacyDraft||style.technique==CBStyleProfile.Look.Technique.Genshin)enable+="#define CB_GI_PAINT 1\n";
      if(legacyDraft||style.technique==CBStyleProfile.Look.Technique.NTE)enable+="#define CB_NTE_PAINT 1\n";
     }
    if(ef&&enable.Length>0)enable+="#define CB_EF_STYLE 1\n";
    if(scene&&include=="PortraitSurface")
     enable+="#define CB_STUDIO_SCENE 1\n"+(draft?"#define CB_SCENE_DRAFT 1\n":"");
    text=text.Replace("#include \""+include+".cginc\"",enable+"#include \"Assets/"+include+".cginc\"");
   }
   return text;
 }
 public static void Prepare(string id,bool draft=false,CBStyleProfile.Look preview=null){
  var look=draft?(CBGameShader.Key(preview)==null?null:preview):Active(id)?.style;
  string dir=draft?DraftFolder(look):Folder(id);
  if(!AssetDatabase.IsValidFolder(dir.TrimEnd('/'))){Directory.CreateDirectory(dir);AssetDatabase.Refresh();}
  foreach(var file in new[]{"Toon","Portrait"}){
   string prefix=draft?dir.Replace("Assets/CBGenerated/Draft/","CharacterBridge/Studio/"):"CharacterBridge/Role/"+id+"/";
   string text=ShaderSource(file,prefix,draft,look);
   string path=draft?Draft(file,look):ShaderPath(id,file);
   Write(path,text);
   var s=AssetDatabase.LoadAssetAtPath<Shader>(path);
   if(!s||!s.isSupported||s.name!=prefix+file||s.FindPropertyIndex("_CBLightShape")<0||ShaderUtil.ShaderHasError(s))
    throw new InvalidDataException(path+" "+(s?string.Join(" / ",ShaderUtil.GetShaderMessages(s).Select(x=>x.message)):"missing"));
  }
 }
 public static Shader LoadDraft(string kind,CBStyleProfile.Look style=null)=>AssetDatabase.LoadAssetAtPath<Shader>(Draft(kind,style));
 // Copy only textures that need different import semantics. Original files and importers stay untouched.
 static Texture2D Data(Texture2D tex,bool color=false){
  if(!tex)return null;
  var path=AssetDatabase.GetAssetPath(tex);
  var imp=AssetImporter.GetAtPath(path) as TextureImporter;
  if(!imp){
   if(tex.isDataSRGB!=color)throw new InvalidDataException("请提供独立的"+(color?" sRGB":"线性")+"贴图 "+tex.name);
   return tex;
  }
  if(imp.textureType==TextureImporterType.Default&&imp.sRGBTexture==color)return tex;
  string dst=Root+"Maps/"+AssetDatabase.AssetPathToGUID(path)+"_"+AssetDatabase.GetAssetDependencyHash(path)+(color?"_s":"_l")+Path.GetExtension(path);
  if(!File.Exists(dst)){
   if(!AssetDatabase.IsValidFolder(Root+"Maps"))AssetDatabase.CreateFolder(Root.TrimEnd('/'),"Maps");
   if(!AssetDatabase.CopyAsset(path,dst))throw new IOException(dst);
  }
  var clone=(TextureImporter)AssetImporter.GetAtPath(dst);
  if(clone.textureType!=TextureImporterType.Default||clone.sRGBTexture!=color||clone.alphaIsTransparency){
   clone.textureType=TextureImporterType.Default;clone.sRGBTexture=color;clone.alphaIsTransparency=false;
   clone.SaveAndReimport();
  }
  return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
 }
 public static void Apply(Material m,CBStyleProfile p,int index){
  if(!m.HasProperty("_CBLightShape"))throw new InvalidDataException("缺少材质工作室着色器，请检查 Unity 控制台。");
  var slot=p.slots[index];var v=p.style;
  if(slot.layout==CBStyleProfile.Layout.FacePair&&
    (CBGameShader.Key(v)==null||slot.part!=Part.Face||!slot.packed))
   throw new InvalidDataException("双侧脸影仅供二代独立脸部，回退前请清除此图与解码方式。");
  if(CBGameShader.Key(v)!=null && m.GetTag("CBGameShader",false,"")!=CBGameShader.Key(v))
   throw new InvalidDataException("请重新编译对应游戏的二代材质 "+v.name);
  var part=slot.part==Part.Auto?(CBGameShader.Key(v)!=null?CBGameShader.Suggest(slot.name):CBTextureMatch.Classify(slot.name)):slot.part;
  bool face=part==Part.Face||part==Part.Eye||slot.part==Part.Auto&&m.GetFloat("_Face")>.5f;
  if(slot.color){m.SetTexture("_MainTex",Data(slot.color,true));m.SetTexture("_Shade",Data(slot.shade?slot.shade:slot.color,true));}
  else if(slot.shade)m.SetTexture("_Shade",Data(slot.shade,true));
  if(slot.normal){m.SetTexture("_NormalXY",Data(slot.normal));m.SetFloat("_Strength",slot.normalScale);}
  if(slot.ink)m.SetTexture("_Ink",Data(slot.ink));
  var packed=slot.layout==CBStyleProfile.Layout.None?null:slot.packed;
  m.SetTexture("_CBPacked",Data(packed));
  m.SetTexture("_CBEmission",Data(slot.emission,true));
  m.SetTexture("_CBRamp",Data(slot.ramp,true));
  m.SetFloat("_Face",face?1:0);
  if(m.HasProperty("_CBWaveShape")){
   int wavePart=part==Part.Face?1:slot.part==Part.Eye&&slot.separateSclera?2:0;
   m.SetVector("_CBWaveShape",new Vector4(v.waveFace?wavePart:0,1,v.waveSoftness,v.waveNose));
   m.SetVector("_CBWaveAnchor",v.waveAnchor);
   m.SetVector("_CBWaveLobes",v.waveLobes);
   m.SetVector("_CBWaveKey",v.waveKey);
  }
  CBEndfield.Apply(m,v,slot);
  m.SetVector("_CBWaveTone",v.waveTone);
  m.SetFloat("_ToneEdge",v.edge);
  m.SetVector("_CBLightShape",v.light);
  m.SetVector("_CBFinishShape",v.finish);
  m.SetVector("_CBChroma",v.chroma);
  m.SetVector("_CBShadowColor",v.shadow);
  if(m.HasProperty("_CBPaintMode"))m.SetVector("_CBPaintMode",new Vector4((int)v.technique,part==Part.Eye?1:0,0,0));
  m.SetVector("_CBPart",new Vector4(face?1:0,part==Part.Hair?1:0,part==Part.Metal?1:0,part==Part.Skin||face?1:0));
  if(v.artInk)CBArtInk.Apply(m,CBOutlineBake.ZoneFor(slot),slot.inkOverride?(Vector4?)slot.inkTint:null);
  else if(m.HasProperty("_CBStrokeStyle"))m.SetVector("_CBStrokeStyle",Vector4.zero);
  m.SetVector("_CBMapOptions",new Vector4(packed?(int)slot.layout:0,slot.emission?1:0,slot.ramp?1:0,slot.positiveY?1:-1));
  EditorUtility.SetDirty(m);
 }
 public static void Validate(CBStyleProfile profile,string[] slots){
  if(profile.slots==null||!slots.SequenceEqual(profile.slots.Select(s=>s.name)))
   throw new InvalidDataException("材质槽名称或顺序已改变，请重新扫描并确认 RenderStyle。");
 }
 public static void ApplyBuild(string id,Material[] mats,string[] names){
  var profile=Active(id);if(!profile)return;
  Validate(profile,names);
  for(int i=0;i<mats.Length;i++)Apply(mats[i],profile,i);
 }
 [Serializable] sealed class EyePair { public string[] eyes=Array.Empty<string>(); }
 // Decode only the eye names. PMX channels may use generated names and
 // their textures may be mirrored. Use the same rest space as UV5.
 public static void FitWave(string id,SkinnedMeshRenderer skin,Material[] mats){
  // Zenless uses the same bind-space eye pair without enabling Wave shading.
  bool NeedsAnchor(Material m)=>m.HasProperty("_CBWaveAnchor")&&m.GetVector("_CBWaveAnchor").w<=.0001f&&
   (m.HasProperty("_CBZenEye")||(m.GetTag("CBShaderGeneration",false)=="2"&&m.HasProperty("_CBPart")&&m.GetVector("_CBPart").x>.5f)||(m.HasProperty("_CBWaveShape")&&m.GetVector("_CBWaveShape").x>.5f));
  if(!mats.Any(NeedsAnchor))return;
  string path="../Input/"+id+"/Performance.json";
  if(!File.Exists(path))path="Assets/Output/"+id+"/Performance.json";
  var eyes=File.Exists(path)?JsonUtility.FromJson<EyePair>(File.ReadAllText(path)).eyes:null;
  var bones=skin.bones;var binds=skin.sharedMesh.bindposes;
  int Find(string name)=>Array.FindIndex(bones,t=>t&&t.name==name);
  if(eyes==null||eyes.Length!=2){
   var config=RoleSettings.PathFor(id);
   var gaze=File.Exists(config)?RoleSettings.Parse(File.ReadAllText(config)).gaze:null;
   if(gaze!=null)eyes=new[]{gaze.left,gaze.right};
   else eyes=new[]{new[]{"eye_l","eye_r"},new[]{"L_eye","R_eye"},new[]{"LeftEye","RightEye"},new[]{"Eye.L","Eye.R"}}.FirstOrDefault(pair=>pair.All(n=>Find(n)>=0));
  }
  int a=eyes==null?-1:Find(eyes[0]),b=eyes==null?-1:Find(eyes[1]);
  if(a<0||b<0||a>=binds.Length||b>=binds.Length){
   Debug.LogWarning("未识别双眼，请为面部光影填写双眼中点和半眼距。");
   return;
  }
  var l=binds[a].inverse.MultiplyPoint3x4(Vector3.zero);
  var r=binds[b].inverse.MultiplyPoint3x4(Vector3.zero);
  Vector4 anchor=(l+r)*.5f;
  anchor.y-=skin.sharedMesh.bounds.min.y;
  anchor.w=Vector3.Distance(l,r)*.5f;
  if(anchor.w<=.0001f){Debug.LogWarning("眼骨重合，请手动标定面部光影。");return;}
  foreach(var m in mats)if(NeedsAnchor(m)){
   m.SetVector("_CBWaveAnchor",anchor);
   if(EditorUtility.IsPersistent(m))EditorUtility.SetDirty(m);
  }
 }
 public static string PortraitPath(string fallback,Material material){
  if(!material||!material.HasProperty("_CBLightShape"))return fallback;
  return Path.GetDirectoryName(AssetDatabase.GetAssetPath(material.shader)).Replace('\\','/')+"/Portrait.shader";
 }
}
