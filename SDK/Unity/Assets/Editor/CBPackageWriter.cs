using CharacterBridge;
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal static class CBPackageWriter {
 public static string Write(string folder,string id,bool local,bool role,bool pmx,Shader portrait){
  var features=new List<string>{"Portrait"};
  if(local)features.Add("EmbeddedRenderer");
  if(role)features.Add("RoleSettings");
  if(pmx)features.Add("PMX");
  if(CBRestStream.Enabled(id))features.Add("RestV2");
  if(local){
   var m=new Material(portrait);
   try{if(m.GetTag("CBLighting",false)=="3")features.Add("Lighting3");}
   finally{Object.DestroyImmediate(m);}
  }
  var path="Assets/Recipes/"+id+"/CharacterBridge.json";
  var p=PackageContract.Create(id,features.ToArray());
  if(File.Exists(path)){
   var spec=PackageContract.Parse(File.ReadAllText(path),id);
   spec.VerifyFeatures(features);
   p.version=spec.version;
   p.requiredFeatures=features.Union(spec.requiredFeatures).ToArray();
   p.optionalFeatures=spec.optionalFeatures.Except(features).ToArray();
  }
  var file=folder+"/CharacterBridge.json";
  File.WriteAllText(file,JsonUtility.ToJson(p,true));
  PackageContract.Parse(File.ReadAllText(file),id).VerifyFeatures(features);
  AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
  return file;
 }
}
