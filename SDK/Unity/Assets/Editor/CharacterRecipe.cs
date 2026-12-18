using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using com.volcano.characterbridge;

[CreateAssetMenu(menuName="CharacterBridge/角色配方")]
public sealed class CharacterRecipe:ScriptableObject {
 [Serializable] public class Finish {
  public string slot;
  public bool eyeOptics;
  [Range(0,2)] public float eyeDepth=1,eyeGloss=1,eyeFibers=1;
  public enum FinishType { [UnityEngine.InspectorName("布料")] Cloth, [UnityEngine.InspectorName("皮肤")] Skin, [UnityEngine.InspectorName("涂层")] Coated, [UnityEngine.InspectorName("丝袜")] Hosiery }
  public FinishType finishType;
  public RainSurface rain=new RainSurface();
  public HybridPalette hybrid;
  [Range(0,1)] public float surfaceMix=.78f;
  [Range(-1,15)] public int surfaceID=-1;
  [Range(0,2)] public float longStreaks=1;
  [Range(0,2)] public float beads=1,runoff=1,speed=1;
  [Range(.4f,2)] public float size=1;
  public Texture2D waterZones;
  [Range(0,1)] public float wet=.65f,latex;
  [Range(0,1.5f)] public float hosiery=1;
  public Texture2D glossMask,rainMask,hosieryMask;
  public HosieryPreset stockings;
  public HosieryFit stockingFit=new HosieryFit();
  public ToonSurfacePreset preset;
  public LilStyle layers=new LilStyle();
  public Texture2D layerMask;
  public SurfaceResponse response=new SurfaceResponse();
  public void Apply(Material m,Texture baseMask){
   m.SetVector("_CBEye",new Vector4(eyeOptics?1:0,eyeDepth,eyeGloss,eyeFibers));
   m.SetVector("_CBWater",new Vector4(beads,runoff,size,speed));
   m.SetVector("_CBKind",new Vector4(finishType==FinishType.Skin?1:0,finishType==FinishType.Coated?1:0,finishType==FinishType.Hosiery?1:0,waterZones?1:0));
   m.SetTexture("_CBZones",waterZones);
   rain.Apply(m);
   if(hybrid)hybrid.Apply(m,surfaceMix,surfaceID,longStreaks);
   else if(m.HasProperty("_SurfaceMix"))m.SetFloat("_SurfaceMix",0);
   m.SetFloat("_WetResponse",wet);m.SetFloat("_Latex",latex);m.SetFloat("_Weave",hosiery);
   m.SetTexture("_GlossZone",glossMask);m.SetTexture("_WetZone",rainMask);
   m.SetTexture("_FabricMask",hosieryMask?hosieryMask:baseMask);
   if(m.HasProperty("_HMode")){
    m.SetFloat("_HMode",0);
    if(stockings){
     if(rain.material==RainSurface.Profile.Glass)throw new InvalidOperationException("丝袜需要不透明皮肤槽位 "+slot);
     if(!m.GetTexture("_FabricMask"))throw new InvalidOperationException("缺少丝袜遮罩 "+slot);
     stockings.Apply(m,stockingFit);
    }
   }
   (preset?preset.values:response).Apply(m);
   layers.Apply(m,layerMask);
  }
 }
 public Profile rig;
 public ArtistStyle style=new ArtistStyle();
 [HideInInspector] public int schema;
 [HideInInspector] public int baseFabricSlot=-1;
 public AnimationClip blink,ambient,action;
 [Serializable] public sealed class LoopBinding {
  [Range(1,254)] public int actionId=1;
  public AudioClip audio;
 }
 public LoopBinding[] danceLoops=Array.Empty<LoopBinding>();
 public Finish[] surfaces;
 public bool useSourceRig=true;
 [MenuItem("CharacterBridge/构建角色包")]
 public static void Build(){BuildBridge.Run();}
 [MenuItem("CharacterBridge/选择第一个角色配方")]
 public static void SelectRecipe(){
  var ids=AssetDatabase.FindAssets("t:CharacterRecipe");
  if(ids.Length>0)Selection.activeObject=AssetDatabase.LoadAssetAtPath<CharacterRecipe>(AssetDatabase.GUIDToAssetPath(ids[0]));
 }
 static AnimationClip NewClip(string folder,string name){
  var c=new AnimationClip{name=name,frameRate=60};
  AssetDatabase.CreateAsset(c,folder+"/"+name+".anim");return c;
 }
 static void Curve(AnimationClip c,string path,Type type,string prop,float[] times,float[] vals){
  var curve=new AnimationCurve();
  for(int i=0;i<times.Length;i++)curve.AddKey(new Keyframe(times[i],vals[i],0,0));
  AnimationUtility.SetEditorCurve(c,EditorCurveBinding.FloatCurve(path,type,prop),curve);
 }
 public static CharacterRecipe Get(Profile source,SkinnedMeshRenderer sm){
  string folder="Assets/Recipes/"+source.id;
  Directory.CreateDirectory(folder);AssetDatabase.Refresh();
  string path=folder+"/Recipe.asset";
  var r=AssetDatabase.LoadAssetAtPath<CharacterRecipe>(path);
  var author=RoleAuthoring.Find(source.id);
  if(!r){
   r=CreateInstance<CharacterRecipe>();r.rig=source;
   r.surfaces=sm.sharedMaterials.Select((m,i)=>new Finish{slot=m.name,wet=i==0?.8f:.18f}).ToArray();
   if(author?.Initialize(r,folder,sm)!=true){
    source.outfit=new Outfit();
    if(source.blinkKeys!=null&&source.blinkKeys.Length>0){
     r.blink=NewClip(folder,"Blink");
     foreach(var k in source.blinkKeys)Curve(r.blink,"",typeof(SkinnedMeshRenderer),"blendShape."+k,new[]{0,.062f,.092f,.206f},new[]{0f,100,100,0});
     source.outfit.blink=new ClipRule{minDelay=2.4f,maxDelay=5.2f};
    }
   }
   AssetDatabase.CreateAsset(r,path);
  }
  if(r.schema==0){
   r.schema=1;r.style=new ArtistStyle();

   foreach(var f in r.surfaces)f.response=new SurfaceResponse();
   foreach(var z in r.rig.outfit.zones??Array.Empty<SoftRegion>())z.response=1;
  }
  if(r.schema<2)foreach(var surface in r.surfaces)surface.layers=new LilStyle();
  while(r.schema<4){
   author?.Upgrade(r,sm,r.schema+1);
   r.schema++;
  }
  if(r.useSourceRig){source.outfit=r.rig.outfit;r.rig=source;}
  if(r.rig.outfit.springs==null||r.rig.outfit.springs.Length==0){
   SpringPreset S(string name,float f,float damp,float bend,float drive)=>new SpringPreset{group=name,frequency=f,damping=damp,maxDegrees=bend,inertia=drive};
   r.rig.outfit.springs=new[]{
    S("Hair",3.35f,.73f,9,.34f),S("Side",4.15f,.76f,8,.30f),S("Fringe",5.9f,.85f,4,.14f),
    S("Coat",4.5f,.79f,7,.28f),S("Strap",3.55f,.65f,13,.46f),S("Sleeve",5.3f,.84f,5,.30f),
    S("Metal",4.6f,.57f,12,.54f)
   };
  }
  if(r.rig.id!=source.id)throw new Exception("配方与角色编号不一致");
  r.style.Validate();r.rig.art=r.style;r.rig.renderApi=2;
  r.rig.Validate();EditorUtility.SetDirty(r);
  return r;
 }
 static void WriteTracks(string path,AnimationClip[] clips,Transform root){
  using var w=new BinaryWriter(File.Create(path));w.Write(0x31424354);w.Write((byte)clips.Length);
  foreach(var c in clips){
   var bindings=AnimationUtility.GetCurveBindings(c);
   var bones=bindings.Where(x=>x.type==typeof(Transform)).GroupBy(x=>x.path).ToArray();
   var face=bindings.Where(x=>x.type==typeof(SkinnedMeshRenderer)).ToArray();
   int n=Mathf.CeilToInt(c.length*60)+1;
   if(bones.Length>255||face.Length>255||n>7201||n<2)throw new Exception("动画片段超过格式限制");
   w.Write(c.name);w.Write(c.length);w.Write(n);w.Write((byte)bones.Length);w.Write((byte)face.Length);
   foreach(var group in bones){
    w.Write(root.Find(group.Key).name);
    var curves="xyzw".Select(ch=>AnimationUtility.GetEditorCurve(c,group.Single(k=>k.propertyName.EndsWith("."+ch)))).ToArray();
    for(int i=0;i<n;i++){
     float t=c.length*i/(n-1);
     var q=new Quaternion(curves[0].Evaluate(t),curves[1].Evaluate(t),curves[2].Evaluate(t),curves[3].Evaluate(t)).normalized;
     w.Write(q.x);w.Write(q.y);w.Write(q.z);w.Write(q.w);
    }
   }
   foreach(var b in face){
    w.Write(b.propertyName.Substring(11));var curve=AnimationUtility.GetEditorCurve(c,b);
    for(int i=0;i<n;i++)w.Write(curve.Evaluate(c.length*i/(n-1)));
   }
  }
 }
 public string[] Bake(SkinnedMeshRenderer sm,bool modelOnly=false){
  var d=rig.outfit;var mats=sm.sharedMaterials;
  if(!modelOnly&&action&&d.actionId!=1)throw new Exception("协议第一版中编号 1 保留给 SideBeat");
  foreach(var s in d.springs)
   if(!(s.frequency>=1&&s.frequency<=12&&s.damping>=.1f&&s.damping<1&&s.maxDegrees>=0&&s.maxDegrees<=45&&s.inertia>=0&&s.inertia<=1))throw new Exception("弹簧预设参数越界 "+s.group);
  foreach(var rule in new[]{d.blink,d.ambient})if(rule!=null&&!(rule.minDelay>=0&&rule.maxDelay>=rule.minDelay))throw new Exception("动画间隔非法，请核对最短和最长时间");
  if(!(d.stiffness>=0&&d.stiffness<=1&&d.slack>=0&&d.slack<=1&&d.damping>=0&&d.damping<=1&&d.legRadius>=0&&d.legRadius<=.18f))throw new Exception("裙摆参数超出范围");
  if(d.contactPairs!=null&&d.contactPairs.Any(n=>!sm.bones.Any(t=>t.name==n)))throw new Exception("找不到接触骨骼");
  if(d.contactPairs!=null&&d.contactPairs.Length%2!=0)throw new Exception("接触线段需要成对的骨骼");
  if(d.skirtRoots!=null&&d.skirtRoots.Length>0&&d.skirtRoots.Length<3)throw new Exception("闭环裙摆至少需要三条骨骼链");
  if(new[]{blink,ambient,modelOnly?null:action}.Where(c=>c).GroupBy(c=>c.name).Any(g=>g.Count()!=1))throw new Exception("动画片段名称不能重复");
  foreach(var z in d.zones??Array.Empty<SoftRegion>())
   if(!(z.response>=0&&z.response<=2&&z.frequency>=2&&z.frequency<=8&&z.damping>=.35f&&z.damping<=1)||string.IsNullOrEmpty(z.shape)||string.IsNullOrEmpty(z.bone)||!sm.bones.Any(b=>b.name==z.bone)||!(z.maxY>z.minY&&z.limitMM>0&&z.limitMM<=8))throw new Exception("请检查局部形变区域 "+z.shape);
  if(surfaces.Length!=mats.Length)throw new Exception("配方与实际材质槽数量不一致");
  foreach(var palette in surfaces.Select(f=>f.hybrid).Where(p=>p).Distinct())palette.Bake();
  for(int i=0;i<mats.Length;i++){
   var f=surfaces[i];var m=mats[i];
   foreach(var tex in new[]{f.glossMask,f.rainMask,f.hosieryMask,f.layerMask,f.waterZones,f.rain.exposureMap,f.rain.metalMap})
    if(tex&&AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex)) is TextureImporter imp&&imp.sRGBTexture)
     throw new Exception("遮罩图必须关闭 sRGB，请检查 "+tex.name);
   f.Apply(m,m.GetTexture("_FabricMask"));
   EditorUtility.SetDirty(m);
  }
  if(d.blink==null)d.blink=new ClipRule();if(d.ambient==null)d.ambient=new ClipRule();
  d.blink.clip=blink?blink.name:"";d.ambient.clip=ambient?ambient.name:"";d.action=!modelOnly&&action?action.name:"";
  var paths=new List<string>();var owned=new HashSet<string>();var driven=new HashSet<string>(rig.joints.Select(x=>x.source));
  var channels=new List<string>();
  foreach(var c in new[]{blink,ambient,modelOnly?null:action}){
   if(!c)continue;
   if(c.length<=0||c.events.Length>0||c.isHumanMotion)throw new Exception("请使用非空、无动画事件的通用动画片段（Generic）");
   paths.Add(AssetDatabase.GetAssetPath(c));
   foreach(var b in AnimationUtility.GetCurveBindings(c)){
    if(b.type==typeof(SkinnedMeshRenderer)&&b.path==""&&b.propertyName.StartsWith("blendShape.")&&c!=action){
     if(sm.sharedMesh.GetBlendShapeIndex(b.propertyName.Substring(11))<0)throw new Exception(b.propertyName);
    }else{
     var bone=sm.transform.Find(b.path);
     if(b.type!=typeof(Transform)||!bone||!b.propertyName.StartsWith("m_LocalRotation.")||driven.Contains(bone.name)!=(c==action)||bone.name==rig.root)throw new Exception("轨道不满足导出条件 "+b.path+" "+b.propertyName);
     if(c==action&&!channels.Contains(bone.name))channels.Add(bone.name);
    }
    if(!owned.Add(b.path+"|"+b.propertyName))throw new Exception("重复的通道 "+b.path);
   }
  }
  d.actionBones=channels.ToArray();
  if(d.skirtRoots!=null&&d.skirtRoots.Length>0){
   var set=sm.bones.ToDictionary(t=>t.name);
   var actual=d.skirtRoots.SelectMany(s=>set[s].GetComponentsInChildren<Transform>(true)).Select(t=>t.name).ToArray();
   if(actual.Distinct().Count()!=actual.Length||!new HashSet<string>(actual).SetEquals(rig.secondary.Where(x=>x.group=="Skirt").Select(x=>x.bone)))throw new Exception("裙摆骨骼链归属异常");
  }
  var mesh=sm.sharedMesh;var v=mesh.vertices;var bones=sm.bones;
  var weights=mesh.GetAllBoneWeights();var counts=mesh.GetBonesPerVertex();
  foreach(var z in d.zones??Array.Empty<SoftRegion>()){
   var delta=new Vector3[v.Length];
   var include=new HashSet<string>(z.weightBones??Array.Empty<string>());
   if(include.Count==0){
    if(string.IsNullOrWhiteSpace(z.weightPrefix)||!z.bone.Contains("_"))throw new Exception("请明确指定权重骨骼 "+z.shape);
    string side=z.bone.Substring(z.bone.LastIndexOf('_'));
    foreach(var b in bones)if(b.name.Contains(z.weightPrefix)&&b.name.EndsWith(side,StringComparison.Ordinal))include.Add(b.name);
   }else if(include.Any(name=>!bones.Any(t=>t.name==name)))throw new Exception("缺少权重骨骼 "+z.shape);
   bool[] selected=bones.Select(b=>include.Contains(b.name)).ToArray();
   int count=0,index=0;
   for(int i=0;i<v.Length;i++){
    float w=0;
    for(int k=0;k<counts[i];k++){
     var influence=weights[index++];if(selected[influence.boneIndex])w+=influence.weight;
    }
    float y=Mathf.InverseLerp(z.minY,z.maxY,v[i].y);
    w*=Mathf.SmoothStep(0,1,Mathf.Min(y,1-y)*4);
    if(w>.001f){delta[i]=Vector3.up*(w*.001f*Mathf.Clamp(z.limitMM,0,8));count++;}
   }
   Debug.Log("PF region "+z.shape+" weighted="+count);
   if(count==0)throw new Exception("未找到有效权重 "+z.shape);
   mesh.AddBlendShapeFrame(z.shape+"+",100,delta,null,null);
   for(int i=0;i<v.Length;i++)delta[i]=-delta[i];
   mesh.AddBlendShapeFrame(z.shape+"-",100,delta,null,null);
  }
  EditorUtility.SetDirty(mesh);EditorUtility.SetDirty(this);
  var file="Assets/Output/"+rig.id+"/Tracks.bytes";
  WriteTracks(file,new[]{blink,ambient}.Where(c=>c).ToArray(),sm.transform);
  if(modelOnly){
   AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
   return new[]{file};
  }
  string moves="Assets/Output/"+rig.id+"/ActionTracks.bytes";
  WriteTracks(moves,new[]{action}.Where(c=>c).ToArray(),sm.transform);
  AssetDatabase.ImportAsset(moves,ImportAssetOptions.ForceSynchronousImport);
  AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
  return new[]{file};
 }
}
