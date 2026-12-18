using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEditor;
using com.volcano.characterbridge;

public static class CBWave25Studio {
 static int Zone(CBStyleProfile.Part p){
  switch(p){
   case CBStyleProfile.Part.Face:return 1;
   case CBStyleProfile.Part.Skin:return 2;
   case CBStyleProfile.Part.Hair:return 3;
   case CBStyleProfile.Part.Cloth:return 4;
   case CBStyleProfile.Part.Metal:return 5;
   default:return 0;
  }
 }
 public static void Apply(Material m,CBStyleProfile profile,CBStyleProfile.Slot slot,CBStyleProfile.Part part){
  if(CBGameShader.Key(profile.style)!="WutheringWaves")return;
  if(!profile.style.wave25){
   if(m.HasProperty("_CB25Layout")){
    m.SetVector("_CB25Layout",Vector4.zero);m.SetVector("_CB25Mix",Vector4.zero);m.SetVector("_CB25Art",Vector4.zero);
   }
   return;
  }
  var p=profile.style;
  int z=slot.waveExclude?0:Zone(part);
  bool face=slot.waveDetail&&z==1&&slot.layout==CBStyleProfile.Layout.FacePair&&slot.packed;
  if(z==1&&slot.waveDetail&& !face)throw new InvalidDataException("脸部细节需要配套的 RGBA 双侧脸影图");
  CBWave25Bake.Assign(m,z,z>1?slot.waveControl:null,face?slot.waveShadow:null,p.waveRamp,p.waveLut,face,p.waveMix25,p.waveArt25);
 }
 public static void Bake(CharacterRecipe r,CBStyleProfile profile,int index){
  BakeMesh(CBStyleAssets.Avatar(r).GetComponentInChildren<SkinnedMeshRenderer>(true),profile,index);
 }
 internal static void BakeMesh(SkinnedMeshRenderer sm,CBStyleProfile profile,int index){
  if(!sm||!sm.sharedMesh||!sm.sharedMesh.isReadable)throw new InvalidDataException("未找到可读的角色网格");
  var slot=profile.slots[index];int zone=Zone(slot.part);
  if(zone==0||slot.waveExclude)throw new InvalidDataException("请先指定脸、皮肤、头发、布料或金属，排除眉睫与表情片。");
  var mesh=sm.sharedMesh;
  var v=profile.style;
  var anchor=zone==1?CBWave25Bake.Anchor(sm,v.waveAnchor):Vector4.zero;
  var bangs=Enumerable.Range(0,profile.slots.Length).Where(j=>profile.slots[j].waveBangs&&profile.slots[j].part==CBStyleProfile.Part.Hair&&!profile.slots[j].waveExclude).ToArray();
  var maps=CBWave25Bake.Make(mesh,index,zone,anchor,v.waveNose,bangs,zone==4||zone==5?256:512);
  if(zone==1){
   slot.layout=CBStyleProfile.Layout.FacePair;slot.packed=maps.field;slot.waveShadow=maps.fringe;
   slot.waveDetail=true;v.waveAnchor=anchor;v.waveFace=true;
  }else slot.waveControl=maps.control;
 }
 public static void Palette(CBStyleProfile.Look v){
  var ramp=CBWave25Bake.Ramp(v.waveDay,v.waveNight);
  var lut=CBWave25Bake.Lut(v.waveLutTune.x,v.waveLutTune.y,v.waveLutTune.z);
  v.waveRamp=ramp;v.waveLut=lut;
 }
 public static void Draw(CBStyleProfile.Look v){
  v.wave25=EditorGUILayout.Toggle("鸣潮 2.5",v.wave25);
  if(!v.wave25)return;
  EditorGUILayout.HelpBox("确认各槽部位，标记前发为投影源，再烘焙脸部。不要将眼线、表情片和眉毛合入脸。贴图生成只写草稿引用。",MessageType.Info);
  v.waveMix25.x=EditorGUILayout.Slider("昼夜色带",v.waveMix25.x,0,1);
  v.waveMix25.y=EditorGUILayout.Slider("角色 LUT",v.waveMix25.y,0,1);
  v.waveMix25.z=EditorGUILayout.Slider("发根接触",v.waveMix25.z,0,1);
  v.waveMix25.w=EditorGUILayout.Slider("刘海投影",v.waveMix25.w,0,1);
  v.waveArt25.x=EditorGUILayout.Slider("材质渐变",v.waveArt25.x,0,1);
  v.waveArt25.y=EditorGUILayout.Slider("环境柔光",v.waveArt25.y,0,1);
  v.waveArt25.z=EditorGUILayout.Slider("演出布光",v.waveArt25.z,0,1);
  v.waveArt25.w=EditorGUILayout.Slider("精修混合",v.waveArt25.w,0,1);
  v.waveRamp=(Texture2D)EditorGUILayout.ObjectField("五区色带 · 256×10",v.waveRamp,typeof(Texture2D),false);
  v.waveLut=(Texture2D)EditorGUILayout.ObjectField("调色表 · 256×16",v.waveLut,typeof(Texture2D),false);
  var labels=new[]{"脸","皮肤","头发","布料","金属"};
  if(v.waveDay==null||v.waveDay.Length!=5)v.waveDay=CBWave25Bake.Warm();
  if(v.waveNight==null||v.waveNight.Length!=5)v.waveNight=CBWave25Bake.Cool();
  for(int i=0;i<5;i++){
   using(new EditorGUILayout.HorizontalScope()){
    GUILayout.Label(labels[i]+"    昼 / 夜",GUILayout.Width(102));
    v.waveDay[i]=EditorGUILayout.ColorField(v.waveDay[i]);
    v.waveNight[i]=EditorGUILayout.ColorField(v.waveNight[i]);
   }
  }
  v.waveLutTune.x=EditorGUILayout.Slider("对比度",v.waveLutTune.x,.65f,1.4f);
  v.waveLutTune.y=EditorGUILayout.Slider("冷暖",v.waveLutTune.y,-.25f,.25f);
  v.waveLutTune.z=EditorGUILayout.Slider("饱和度",v.waveLutTune.z,.5f,1.5f);
 }
 public static void Slot(CBStyleProfile.Slot slot){
  slot.waveExclude=EditorGUILayout.Toggle("跳过专属材质处理",slot.waveExclude);
  if(slot.waveExclude)return;
  if(slot.part==CBStyleProfile.Part.Hair)slot.waveBangs=EditorGUILayout.Toggle("刘海投影源",slot.waveBangs);
  if(slot.part==CBStyleProfile.Part.Face){
   slot.waveDetail=EditorGUILayout.Toggle("使用鼻颊 BA 通道",slot.waveDetail);
   slot.waveShadow=(Texture2D)EditorGUILayout.ObjectField("刘海方向及接触图",slot.waveShadow,typeof(Texture2D),false);
  }else slot.waveControl=(Texture2D)EditorGUILayout.ObjectField("渐变/遮蔽/光泽/边缘",slot.waveControl,typeof(Texture2D),false);
 }
}

// Only these preview values are kept in memory. No account data or cfg paths go into assets.
public sealed class CBWave25Preview {
 public readonly LightingRig rig=new LightingRig();
 public bool adaptiveInk=true;
 public float closeInk=1.22f,startInk=2,endInk=12,farInk=0;
 public void ApplyLines(){
  com.volcano.characterbridge.Portrait.SetIllustration(veil,ink);
  com.volcano.characterbridge.Portrait.SetInkDistance(adaptiveInk,closeInk,startInk,endInk,farInk);
 }
 public float shadow=.31f,soft=.56f,mix=.72f,veil=.72f,ink=1,fov=20,headTurn=11;
 public bool camera=true,active=true;
 public string label="默认光照";
 public readonly Dictionary<string,float> performance=new Dictionary<string,float>(StringComparer.OrdinalIgnoreCase);
 public readonly Dictionary<string,float> overrides=new Dictionary<string,float>(StringComparer.OrdinalIgnoreCase);
 public static CBWave25Preview Read(string file,string id){
  var p=new CBWave25Preview();
  string section="";var values=new Dictionary<string,string>();
  foreach(string raw in File.ReadLines(file)){
   var l=raw.Trim();if(l.Length==0||l.StartsWith("#"))continue;
   if(l.StartsWith("[")){section=l;continue;}
   int split=l.IndexOf('=');if(split<1)continue;
   var key=l.Substring(0,split).Trim();var value=l.Substring(split+1).Trim();
   if(section=="[Performance."+id+"]"){
    if(float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float slider)&&!float.IsInfinity(slider)&&!float.IsNaN(slider))p.performance[key]=slider;
   }else if(section=="[Role."+id+"]"){
    if(float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var number)&&!float.IsInfinity(number)&&!float.IsNaN(number))p.overrides[key]=number;
   }else if(new[]{"[日间室外]","[室内与夜间]","[环境光照]","[渲染]","[预览摄影棚]","[场景切换]"}.Contains(section))values[key]=value;
  }
  if(values.Count==0&&p.performance.Count==0&&p.overrides.Count==0)throw new InvalidDataException("未识别 CharacterBridge 配置");
  float Get(string name,float old,float min=0,float max=3){
   return values.TryGetValue(name,out var str)&&float.TryParse(str,NumberStyles.Float,CultureInfo.InvariantCulture,out float n)&&!float.IsNaN(n)&&!float.IsInfinity(n)?Mathf.Clamp(n,min,max):old;
  }
  bool Flag(string name)=>!values.TryGetValue(name,out var text)||!bool.TryParse(text,out var v)||v;
  var a=p.rig;p.active=Flag("三场景光照");a.sceneResponse=Flag("多光源响应");
  a.studioGain=Get("预览曝光",a.studioGain);a.fill=Get("柔光补偿",a.fill);a.key=Get("主光塑形",a.key);a.rim=Get("边缘光",a.rim);
  a.azimuth=Get("主光水平角",a.azimuth,-180,180);a.elevation=Get("主光仰角",a.elevation,-90,90);
  a.shadow=Get("自阴影倍率",a.shadow);a.dayGain=Get("室外曝光",a.dayGain);a.sky=Get("天光倍率",a.sky);
  a.sun=Get("日照倍率",a.sun);a.dayEdge=Get("日间轮廓光",a.dayEdge);a.shadeGain=Get("暗处曝光",a.shadeGain);
  a.bounce=Get("暗部反射",a.bounce);a.roof=Get("屋顶遮光",a.roof,0,1);
  p.shadow=Get("角色自阴影",p.shadow,0,1);p.soft=Get("自阴影柔和度",p.soft,0,1);p.mix=Get("场景融合",p.mix,0,1);
  p.adaptiveInk=Flag("描边随距离变化");p.closeInk=Get("近景描边倍率",p.closeInk,1,2);
  p.startInk=Get("描边渐细起点",p.startInk,.4f,6);p.endInk=Get("描边渐细终点",p.endInk,1,28);
  p.farInk=Get("远景描边倍率",p.farInk,0,1);
  p.veil=Get("刘海透眼强度",p.veil,0,1);p.ink=Get("分材质描边宽度",p.ink);
  p.label="已读取客户端灯光 · "+id+" 的 "+p.overrides.Count+" 项数值";
  return p;
 }
 public void Controls(Material[] mats,string id){
  if(overrides.Count==0)return;
  string path=RoleSettings.PathFor(id);
  if(!File.Exists(path))path="Assets/Recipes/"+id+"/RoleSettings.json";
  if(!File.Exists(path))return;
  var role=RoleSettings.Parse(File.ReadAllText(path));
  foreach(var c in role.controls){
   if(!overrides.TryGetValue(c.id,out float v)||(c.target!="vector"&&c.target!="float"))continue;
   for(int j=0;j<mats.Length;j++)if(c.Matches(j)&&mats[j].HasProperty(c.property))c.Apply(mats[j],Mathf.Clamp(v,c.min,c.max));
  }
 }
 public void Scene(Material m,int test,Vector3 axis){
  if(!m.HasProperty("_CBSceneState")||test<5||test>7||!active)return;
  float day=test==5?1:0,cover=test==6?rig.roof:0;
  if(test==6)day=1-cover;
  float sun=(test==7?.12f:1)*Mathf.Lerp(1,rig.sun,day)*(test==6?.12f:1);
  float sky=Mathf.Lerp(1,rig.sky,day)*(1-.78f*cover);
  Vector4 top=(test==7?new Vector4(.07f,.085f,.13f,0):new Vector4(.43f,.49f,.59f,0))*sky;
  Vector4 floor=(test==7?new Vector4(.04f,.04f,.06f,0):new Vector4(.16f,.14f,.16f,0))*sky;
  m.SetVector("_CBRigCurve",new Vector4(Mathf.Lerp(1,Mathf.Lerp(rig.shadeGain,rig.dayGain,day),mix),
   mix*rig.bounce*(1-day),0,mix*rig.dayEdge*day*Mathf.Clamp01(sun)));
  m.SetVector("_CBLampTest",new Vector4(0,0,0,rig.sceneResponse?0:mix));
  if(!rig.sceneResponse){m.SetVector("_CBTestSky",top);m.SetVector("_CBTestFloor",floor);m.SetVector("_CBTestSun",new Vector4(1,1,1,sun));return;}
  m.SetVector("_CBSceneState",new Vector4(mix,day,0,0));m.SetVector("_CBSceneAxis",axis);
  m.SetVector("_CBSceneSky",top);m.SetVector("_CBSceneFloor",floor);
  m.SetVector("_CBSceneSun",new Vector4(1,1,1,Mathf.Clamp01(sun)));m.SetVector("_CBReceiver",m.GetVector("_CBPart"));
 }
}
