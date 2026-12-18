using System;
using System.IO;
using System.Linq;
using UnityEngine;
namespace com.volcano.characterbridge {
public static class CharacterAsset {
 public static string Key(string id)=>"characterbridge/"+id.ToLowerInvariant()+".bundle";
 public static bool IsKey(string key){
  const string prefix="characterbridge/";
  if(string.IsNullOrEmpty(key)||key.Length<=prefix.Length+7||!key.StartsWith(prefix,StringComparison.Ordinal)||!key.EndsWith(".bundle",StringComparison.Ordinal))return false;
  for(int i=prefix.Length;i<key.Length-7;i++)if(!char.IsLetterOrDigit(key[i]))return false;
  return true;
 }
 public static Profile Read(AssetBundle bundle,string key){
  if(!bundle||!IsKey(key))throw new InvalidDataException("Invalid character pack "+key);
  var data=bundle.LoadAllAssets<TextAsset>().Single(x=>x.name=="CharacterProfile");
  var p=JsonUtility.FromJson<Profile>(data.text);
  p.Validate();
  if(p.upperContact!=null){
   if(p.upperContact.version!=1)p.upperContact=null;
   else p.upperContact.pressure=p.upperContact.correction=p.upperContact.recovery=p.upperContact.response=1;
  }
  if(p.renderApi!=2||p.art==null||p.outfit==null||Key(p.id)!=key)throw new InvalidDataException("Profile/key or API mismatch");
  p.art.Validate();
  var file=RoleSettings.PathFor(p.id).ToLowerInvariant();
  if(bundle.Contains(file)){
   var settings=bundle.LoadAsset<TextAsset>(file);
   if(!settings)throw new InvalidDataException("Invalid role descriptor");
   p.art.role=RoleSettings.Parse(settings.text);
   const string performance="assets/cbperformance.json";
   if(bundle.Contains(performance)){
    var asset=bundle.LoadAsset<TextAsset>(performance);
    if(!asset||!LocalRenderer(bundle))throw new InvalidDataException("PMX requires embedded rendering");
    var stage=p.art.role.performance=PmxPerformance.Parse(asset.text);
    if(stage.emitters.Length>0){
     stage.particles=bundle.LoadAsset<Shader>("assets/cbparticles.shader");
     if(!stage.particles||!stage.particles.isSupported||stage.particles.name!="Hidden/CharacterBridge/LocalParticles")
      throw new InvalidDataException("PMX particle shader");
    }
   }
  }
  const string handFile="assets/cbhands.json";
  if(bundle.Contains(handFile)){
   try{
    var raw=bundle.LoadAsset<TextAsset>(handFile);
    if(raw&&raw.text.Length<8192)p.hands=JsonUtility.FromJson<HandProfile>(raw.text);
   }catch(ArgumentException){Debug.LogWarning("Invalid hand data, measuring at runtime");}
  }
  const string profile="assets/cbequipment.json";
  if(bundle.Contains(profile)){
   try{
    var fileData=bundle.LoadAsset<TextAsset>(profile);
    if(fileData&&fileData.text.Length<=16384)p.equipment=JsonUtility.FromJson<EquipmentProfile>(fileData.text);
   }catch(ArgumentException){Debug.LogWarning("Invalid equipment profile, measuring at runtime");}
  }
  RoleModule.Find(p.id)?.Configure(p);
  return p;
 }
 public static bool LocalRenderer(AssetBundle bundle)=>bundle && bundle.Contains("assets/portrait.shader");
 public static Shader ResolveRenderer(Profile p,AssetBundle bundle,AssetBundle shared,SkinnedMeshRenderer skin){
  bool local=LocalRenderer(bundle);
  if(local?p.art.role==null:p.art.role?.outline!=null)throw new InvalidDataException("Inconsistent rendering contract");
  var source=local?bundle:shared;
  if(!source)throw new InvalidDataException("Renderer missing");
  var shader=source.LoadAsset<Shader>("assets/portrait.shader");
  var toon=source.LoadAsset<Shader>("assets/toon.shader");
  string prefix=local?"CharacterBridge/Role/"+p.id+"/":"CharacterBridge/";
  if(!shader||!shader.isSupported||shader.name!=prefix+"Portrait"||!toon||!toon.isSupported||toon.name!=prefix+"Toon")
   throw new InvalidDataException("Incompatible role shaders");
  if(!skin||skin.sharedMaterials.Length==0||skin.sharedMaterials.Any(m=>!m||m.shader!=toon))
   throw new InvalidDataException("Unexpected Toon material");
  p.art.role?.ValidateSkin(skin);
  p.art.role?.performance?.Bind(skin);
  RoleControl.ValidateShaders(p.art.role,skin.sharedMaterials,shader);
  p.optics=new EyeLayout(p,skin);
  var probe=new Material(shader);
  try{
   var o=p.art.role?.outline;
   if(probe.FindPass("VisiblePortrait")!=0||probe.FindPass("CompositePortrait")!=1||!probe.HasProperty("_Fabric")||
     (o!=null&&probe.FindPass(o.pass)<3))throw new InvalidDataException("Renderer pass contract");
  }finally{
   if(Application.isPlaying)UnityEngine.Object.Destroy(probe);else UnityEngine.Object.DestroyImmediate(probe);
  }
  return shader;
 }
}
}