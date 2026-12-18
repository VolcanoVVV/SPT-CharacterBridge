using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using com.volcano.characterbridge;

// Standalone build. Only Emotes.json, motion streams and explicitly bound audio
// are needed. No character prefab, WTT template, scene or model recipe is loaded.
public static class ActionBookBuilder {
 public static void Run(){
  string id=Environment.GetEnvironmentVariable("CB_BOOK");
  if(!System.Text.RegularExpressions.Regex.IsMatch(id??"","^[a-z0-9][a-z0-9_-]{0,47}$"))throw new Exception("Invalid pack id");
  string src="../ActionPacks/"+id+"/", folder="Assets/Output/Books/"+id, output="../Build/Books/"+id+"/";
  string catalog=folder+"/Emotes.json";
  Directory.CreateDirectory(folder);Directory.CreateDirectory(output);
  File.Copy(src+"Emotes.json",catalog,true);
  var meta=JsonUtility.FromJson<Library>(File.ReadAllText(catalog));
  if(meta==null||meta.items==null||meta.items.Length==0||!System.Text.RegularExpressions.Regex.IsMatch(meta.profile??"","^(\\*|[a-zA-Z0-9]+)$"))throw new Exception("Expected profile and items");
  var files=new List<string>{catalog};
  int index=0;
  foreach(string file in Directory.GetFiles(src,"*.motion").OrderBy(x=>x,StringComparer.Ordinal)){
   string dest=folder+"/Motion"+index++ +".bytes";
   File.Copy(file,dest,true);files.Add(dest);
  }
  if(index==0)throw new Exception("No .motion data");
  AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
  EmoteAudio.Include(src,folder,catalog,files,null);
  var name="cb-actions-"+id+".bundle";
  var build=new AssetBundleBuild{assetBundleName=name,assetNames=files.ToArray()};
  var result=BuildPipeline.BuildAssetBundles(output,new[]{build},BuildAssetBundleOptions.StrictMode|BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64);
  if(!result||result.GetAllDependencies(name).Length!=0)throw new Exception("Action pack dependencies");
  var b=AssetBundle.LoadFromFile(Path.GetFullPath(output+name));
  if(!b)throw new Exception("Action asset could not be loaded");
  try{
   var library=Library.Read(b);
   if(b.LoadAllAssets<GameObject>().Length!=0)throw new Exception("Unexpected model");
   foreach(var item in library.items)if(item.data.plan!=null)
    Debug.Log("CB TIMING "+item.id+" "+item.data.plan);
   Debug.Log("CB BOOK PASS "+id+" "+library.profile+" "+string.Join(", ",library.items.Select(x=>x.id+"="+x.clip)));
  }finally{b.Unload(true);}
 }
 public static void Examples(){
  var sample=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  var b=AssetBundle.LoadFromFile(Path.GetFullPath("../ServerStage/SPT_Runtime/user/mods/Volcano-"+sample+"/bundles/characterbridge/actions/"+sample.ToLowerInvariant()+".bundle"));
  try{
   var source=b.LoadAllAssets<TextAsset>().Single(t=>t.name=="ActionTracks");
   var path="../ActionPacks/sidebeat/SideBeat.motion";
   if(!File.Exists(path))File.WriteAllBytes(path,source.bytes);
  }finally{b.Unload(true);}
  foreach(var id in new[]{"sidebeat","lobby-idle"}){
   Environment.SetEnvironmentVariable("CB_BOOK",id);
   Run();
  }
  Environment.SetEnvironmentVariable("CB_BOOK",null);
  PackExporter.WriteZip(sample,"../Build/"+sample+"-ModelOnly.zip",true);
 }
}