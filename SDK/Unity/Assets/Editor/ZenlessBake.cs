using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Editor only. No changes to profile, playback, installed client or mesh layout.
internal static class ZenlessBake {
 enum Finish { [UnityEngine.InspectorName("自动")] Auto, [UnityEngine.InspectorName("皮革")] Leather, [UnityEngine.InspectorName("缎面")] Satin, [UnityEngine.InspectorName("府绸")] Poplin, [UnityEngine.InspectorName("涂层")] Coat, [UnityEngine.InspectorName("漆皮")] Patent, [UnityEngine.InspectorName("薄纱")] Sheer, [UnityEngine.InspectorName("合金")] Alloy, [UnityEngine.InspectorName("珍珠")] Pearl }
 [Serializable] sealed class Zone {
  public string[] slots=Array.Empty<string>();
  public string finish="",mask="";
  public float[] response=Array.Empty<float>();
 }
 [Serializable] sealed class Style {
  public int version=0;
  public float[] rig=Array.Empty<float>();
  public Zone[] zones=Array.Empty<Zone>();
  public string faceSDF="";
 }
 static Vector4 Values(float[] v,string label){
  if(v==null||v.Length!=4||v.Any(x=>float.IsNaN(x)||x<0||x>2))
   throw new InvalidDataException("Zenless 2.0 "+label+" 需要四个 0 到 2 的数值");
  return new Vector4(v[0],v[1],v[2],v[3]);
 }
 public static void Apply(string id,SkinnedMeshRenderer skin,string[] names,string input,string output){
  var mats=skin.sharedMaterials;
  var dir="Assets/Recipes/"+id+"/";
  var file=dir+"Zenless.json";
  if(!mats.Any(m=>m.HasProperty("_CBZenParams"))){
   if(File.Exists(file))throw new InvalidDataException("先同步 Zenless 2.0 私有 Shader 属性");
   return;
  }
  if(mats.Length!=names.Length||mats.Any(m=>!m.HasProperty("_CBZenParams")||!m.HasProperty("_CBZenMask")))
   throw new InvalidDataException("Zenless 2.0 材质不完整");
  var style=File.Exists(file)?JsonUtility.FromJson<Style>(File.ReadAllText(file)):
    new Style{version=2,rig=new[]{1f,1f,1f,1f}};
  if(style==null||style.version!=2||style.zones==null)throw new InvalidDataException("Zenless.json version 2");
  var rig=Values(style.rig,"rig");
  var masks=new Dictionary<string,Texture2D>();
  Texture2D Map(string path){
   if(masks.TryGetValue(path,out var found))return found;
   if(!File.Exists(path))throw new FileNotFoundException(path);
   var map=new Texture2D(2,2,TextureFormat.RGBA32,true,true){name="ZenlessMask"+masks.Count,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
   if(!map.LoadImage(File.ReadAllBytes(path))||map.width>4096||map.height>4096)
    throw new InvalidDataException("Zenless 2.0 遮罩无效 "+path);
   map.Apply(true,true);
   AssetDatabase.CreateAsset(map,output+"/"+map.name+".asset");
   masks.Add(path,map);
   return map;
  }
  string Local(string name){
   if(Path.GetFileName(name)!=name||!name.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("配方只接受当前目录中的 PNG "+name);
   return dir+name;
  }
  string face=string.IsNullOrEmpty(style.faceSDF)?input+"FaceSDF.png":Local(style.faceSDF);
  bool sdf=!string.IsNullOrEmpty(style.faceSDF)||File.Exists(face);
  var groups=new Dictionary<string,Zone>(StringComparer.Ordinal);
  foreach(var z in style.zones){
   if(z.slots==null||z.slots.Length==0||!Enum.GetNames(typeof(Finish)).Contains(z.finish))throw new InvalidDataException("Zenless finish "+z.finish);
   foreach(var name in z.slots){
    if(names.Count(n=>n==name)!=1||groups.ContainsKey(name))throw new InvalidDataException("未知或重复的材质名 "+name);
    groups.Add(name,z);
   }
  }
  // Continuous eye-relative scale shared by every hair submesh. The fallback
  // uses the average human crown height when the source has no eye rig.
  var mesh=skin.sharedMesh;
  var anchor=mats[0].GetVector("_CBWaveAnchor");
  var crown=mesh.bounds.size.y-anchor.y;
  // Locate the foremost point on the centre of the facial skin below the eyes.
  // Ignore mouth cards and the backs of double-sided shells.
  Vector4 tip=Vector4.zero;
  if(anchor.w>.0001f){
   var rest=new List<Vector4>();
   mesh.GetUVs(4,rest);
   if(rest.Count==mesh.vertexCount){
    for(int s=0;s<mats.Length;s++){
     if(!mats[s].HasProperty("_Face")||mats[s].GetFloat("_Face")<.5f)continue;
     foreach(int j in mesh.GetTriangles(s)){
      var pos=(rest[j]-anchor)/anchor.w;
      if(Mathf.Abs(pos.x)>.16f||pos.y>-.46f||pos.y< -1.66f||pos.z<.42f||pos.z<=tip.z)continue;
      tip=new Vector4(0,pos.y,pos.z,1);
     }
    }
   }
  }
  var height=Mathf.Clamp(crown,.066f,.195f);
  if(anchor.w<=.0001f)height=.14f;
  for(int i=0;i<mats.Length;i++){
   var m=mats[i];
   Vector4 response=Vector4.one;
   var type=Finish.Auto;
   Texture2D mask=null;
   if(groups.TryGetValue(names[i],out var zone)){
    type=(Finish)Enum.Parse(typeof(Finish),zone.finish);
    response=Values(zone.response,names[i]);
    if(!string.IsNullOrEmpty(zone.mask))mask=Map(Local(zone.mask));
   }
   m.SetVector("_CBZenParams",new Vector4((int)type,height,mask?1:0,sdf?1:0));
   m.SetVector("_CBZenTip",tip);
   m.SetVector("_CBZenResponse",response);
   m.SetVector("_CBZenRig",rig);
   if(mask)m.SetTexture("_CBZenMask",mask);
   if(sdf)m.SetTexture("_CBZenSDF",Map(face));
   EditorUtility.SetDirty(m);
  }
  Debug.Log($"ZENLESS 2.0 {id} slots={names.Length} configured={groups.Count} crown={height:F4} tip={tip.y:F3} masks={masks.Count} sdf={sdf}");
 }
}

