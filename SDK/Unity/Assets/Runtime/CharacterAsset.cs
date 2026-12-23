using System;
using System.IO;
using System.Linq;
using UnityEngine;
namespace CharacterBridge {
public static class CharacterAsset {
 public static string Key(string id)=>"characterbridge/"+id.ToLowerInvariant()+".bundle";
 public static bool IsKey(string key){
#if CB_IL2CPP
  return key!=null&&RoleDiscovery.RoleKey(key);
#else
  const string prefix="characterbridge/";
  if(string.IsNullOrEmpty(key)||key.Length<=prefix.Length+7||!key.StartsWith(prefix,StringComparison.Ordinal)||!key.EndsWith(".bundle",StringComparison.Ordinal))return false;
  for(int i=prefix.Length;i<key.Length-7;i++)if(!char.IsLetterOrDigit(key[i]))return false;
  return true;
#endif
 }
#if CB_IL2CPP
 public static Profile Read(AssetBundle bundle,string key)=>ReadDisplay(bundle,key,out _);
 internal static Profile ReadDisplay(AssetBundle bundle,string key,out RigAssets assets){
  if(!bundle||!IsKey(key))throw new InvalidDataException("Invalid character pack "+key);
  var stem=key["characterbridge/".Length..^".bundle".Length];
  assets=new RigAssets(bundle,stem);
  var addresses=assets.Addresses;
  var p=RigMetadata.Read(stem,assets.ProfileJson,assets.Descriptor,assets.Hands,assets.Vertices);
  if(p.art==null||p.outfit==null)throw new InvalidDataException("CB110 incomplete CharacterProfile");
  p.secondary??=Array.Empty<MotionNode>();
  p.blinkKeys??=Array.Empty<string>();
  var contract=p.package;
#else
 public static Profile Read(AssetBundle bundle,string key){
  if(!bundle||!IsKey(key))throw new InvalidDataException("Invalid character pack "+key);
  var data=bundle.LoadAllAssets<TextAsset>().Single(x=>x.name=="CharacterProfile");
  var p=JsonUtility.FromJson<Profile>(data.text);
  string json=null;
  var addresses=new RigAddresses(bundle.GetAllAssetNames());
  if(addresses.Has(PackageContract.Address)){
   var descriptor=bundle.LoadAsset<TextAsset>(PackageContract.Address);
   if(!descriptor)throw new InvalidDataException("CB100 unreadable manifest");
   json=descriptor.text;
  }
  var contract=PackageReader.Read(p,json);
  p.package=contract;
#endif
  if(contract.unavailable.Length!=0)Debug.LogWarning("CB113 "+p.id+" optional features unavailable "+string.Join(",",contract.unavailable));
  if(p.upperContact!=null){
   if(p.upperContact.version!=1)p.upperContact=null;
   else p.upperContact.pressure=p.upperContact.correction=p.upperContact.recovery=p.upperContact.response=1;
  }
  if(Key(p.id)!=key)throw new InvalidDataException("Profile/key or API mismatch");
  p.art.Validate();
  var file=RoleSettings.PathFor(p.id).ToLowerInvariant();
  addresses.CheckRequired(contract,file);
  if(addresses.Has(file)){
   var settings=RigAssets.Load<TextAsset>(bundle,file);
   if(!settings)throw new InvalidDataException("Invalid role descriptor");
   p.art.role=RoleSettings.Parse(settings.text);
   const string performance=RigAddresses.Performance;
   if(addresses.Has(performance)){
    var asset=RigAssets.Load<TextAsset>(bundle,performance);
    if(!asset||!addresses.Has(RigAddresses.Portrait))throw new InvalidDataException("PMX requires embedded rendering");
    var stage=p.art.role.performance=PmxPerformance.Parse(asset.text);
    if(stage.emitters.Length>0){
     stage.particles=RigAssets.Load<Shader>(bundle,"assets/cbparticles.shader");
     if(!stage.particles||!stage.particles.isSupported||stage.particles.name!="Hidden/CharacterBridge/LocalParticles")
      throw new InvalidDataException("PMX particle shader");
    }
   }
  }
#if !CB_IL2CPP
  const string handFile="assets/cbhands.json";
  if(addresses.Has(handFile)){
   try{
    var raw=bundle.LoadAsset<TextAsset>(handFile);
    if(raw&&raw.text.Length<8192)p.hands=JsonUtility.FromJson<HandProfile>(raw.text);
   }catch(ArgumentException){Debug.LogWarning("Invalid hand data, measuring at runtime");}
  }
#endif
  const string profile="assets/cbequipment.json";
  if(addresses.Has(profile)){
#if CB_IL2CPP
   p.equipment=ReadEquipment(RigAssets.Load<TextAsset>(bundle,profile).text,p.id,assets.Vertices);
#else
   try{
    var fileData=bundle.LoadAsset<TextAsset>(profile);
    if(fileData&&fileData.text.Length<=16384)p.equipment=JsonUtility.FromJson<EquipmentProfile>(fileData.text);
   }catch(ArgumentException){Debug.LogWarning("Invalid equipment profile, measuring at runtime");}
#endif
  }
  RoleModule.Find(p.id)?.Configure(p);
  return p;
 }
#if CB_IL2CPP
 internal static EquipmentProfile ReadEquipment(string json,string id,int vertices){
  if(json is not { Length: >0 and <=16384 })return null;
  try{
   var cache=RigMetadata.ReadSettings<EquipmentProfile>(json);
   return cache?.Valid(id,vertices)==true?cache:null;
  }catch(System.Text.Json.JsonException){return null;}
 }
#endif
 public static bool LocalRenderer(AssetBundle bundle)=>bundle && new RigAddresses(bundle.GetAllAssetNames()).Has(RigAddresses.Portrait);
 public static Shader ResolveRenderer(Profile p,AssetBundle bundle,AssetBundle shared,SkinnedMeshRenderer skin)=>
  ResolveRenderer(p,bundle,shared,skin,LocalRenderer(bundle));
 internal static Shader ResolveDisplay(Profile p,AssetBundle bundle,AssetBundle shared,RigAssets assets)=>
  ResolveRenderer(p,bundle,shared,assets.Avatar,assets.Addresses.Has(RigAddresses.Portrait));
 static Shader ResolveRenderer(Profile p,AssetBundle bundle,AssetBundle shared,SkinnedMeshRenderer skin,bool local){
  if(local?p.art.role==null:p.art.role?.outline!=null)throw new InvalidDataException("Inconsistent rendering contract");
  var source=local?bundle:shared;
  if(!source)throw new InvalidDataException("Renderer missing");
  var shader=RigAssets.Load<Shader>(source,RigAddresses.Portrait);
  var toon=RigAssets.Load<Shader>(source,"assets/toon.shader");
  string prefix=local?"CharacterBridge/Role/"+p.id+"/":"CharacterBridge/";
  if(!shader||!shader.isSupported||shader.name!=prefix+"Portrait"||!toon||!toon.isSupported||toon.name!=prefix+"Toon")
   throw new InvalidDataException("Incompatible role shaders");
  if(!skin)throw new InvalidDataException("Missing role skin");
  var materials=skin.sharedMaterials;
  if(materials.Length==0||materials.Any(m=>!m||m.shader!=toon))
   throw new InvalidDataException("Unexpected Toon material");
  p.art.role?.ValidateSkin(skin);
  p.art.role?.performance?.Bind(skin);
  RoleControl.ValidateShaders(p.art.role,materials,shader);
  p.optics=new EyeLayout(p,skin);
  var probe=new Material(shader);
  try{
   PackageReader.Verify(p,local,probe,skin);
   string module=probe.GetTag("CBFoundation",false,"");
   if(materials.Any(m=>m.GetTag("CBFoundation",false,"")!=module))
    throw new InvalidDataException("CB502 角色与材质的渲染模块不一致");
   string weather=probe.GetTag("CBWeather",false,"");
   if((weather!=""&&weather!="1")||materials.Any(m=>m.GetTag("CBWeather",false,"")!=weather))
    throw new InvalidDataException("CB503 环境接口版本无效或未配对");
   var rest=probe.GetTag("CBRest",false,"");
   if(materials.Any(m=>m.GetTag("CBRest",false,"")!=rest))
    throw new InvalidDataException("Toon and Portrait bind stream mismatch");
   if(rest.Length!=0){
    var mesh=skin.sharedMesh;
    var channel=UnityEngine.Rendering.VertexAttribute.Color;
    if(rest!="Color32F"||!mesh||!mesh.HasVertexAttribute(channel)||mesh.GetVertexAttributeDimension(channel)!=4||
       mesh.GetVertexAttributeFormat(channel)!=UnityEngine.Rendering.VertexAttributeFormat.Float32)
     throw new InvalidDataException("Unsupported or missing bind stream "+rest);
    // Reject ordinary vertex colours paired with a RestV2 shader during loading.
#if CB_IL2CPP
    var count=mesh.vertexCount;
    var uv=new Il2CppSystem.Collections.Generic.List<Vector4>(count);
    mesh.GetUVs(4,uv);
    if(count<=0||uv.Count!=count)throw new InvalidDataException("Incomplete bind stream");
    var coordinates=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector4>(count);
    uv.CopyTo(coordinates,0);
    var colors=mesh.colors;
    try{VerifyRest(coordinates.AsSpan(),colors.AsSpan());}
    finally{GC.KeepAlive(coordinates);GC.KeepAlive(colors);}
#else
    var uv=new System.Collections.Generic.List<Vector4>(mesh.vertexCount);
    mesh.GetUVs(4,uv);
    var data=mesh.colors;
    if(uv.Count==0||uv.Count!=mesh.vertexCount||data.Length!=uv.Count)throw new InvalidDataException("Incomplete bind stream");
    for(int j=0;j<uv.Count;j++)
     if(!uv[j].Equals((Vector4)data[j])||float.IsInfinity(uv[j].sqrMagnitude)||float.IsNaN(uv[j].sqrMagnitude))
      throw new InvalidDataException("Damaged bind stream at vertex "+j);
#endif
   }
   var o=p.art.role?.outline;
   if(probe.FindPass("VisiblePortrait")!=0||probe.FindPass("CompositePortrait")!=1||!probe.HasProperty("_Fabric")||
     (o!=null&&probe.FindPass(o.pass)<3))throw new InvalidDataException("Renderer pass contract");
  }finally{
   if(Application.isPlaying)UnityEngine.Object.Destroy(probe);else UnityEngine.Object.DestroyImmediate(probe);
  }
  return shader;
 }
#if CB_IL2CPP
 // Avoid one native list lookup and several Unity method calls per vertex.
 internal static void VerifyRest(ReadOnlySpan<Vector4> uv,ReadOnlySpan<Color> data){
  if(uv.IsEmpty||uv.Length!=data.Length)throw new InvalidDataException("Incomplete bind stream");
  for(int i=0;i<uv.Length;i++){
   var v=uv[i];
   var c=data[i];
   if(v.x!=c.r||v.y!=c.g||v.z!=c.b||v.w!=c.a||!float.IsFinite(v.x*v.x+v.y*v.y+v.z*v.z+v.w*v.w))
    throw new InvalidDataException("Damaged bind stream at vertex "+i);
  }
 }
#endif
}
}
