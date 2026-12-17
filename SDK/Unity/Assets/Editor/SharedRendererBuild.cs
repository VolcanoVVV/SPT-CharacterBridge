using System.IO;
using UnityEngine;
using UnityEditor;

// Build only the fallback shaders used by API 2 packs without a private renderer.
public static class SharedRendererBuild {
 public static void Run()=>BuildTo("../Build/Shared/");
 public static void Rain()=>BuildTo("../Build/Rain/Renderer/");
 public static void Hosiery()=>BuildTo("../Build/Hosiery/Renderer/");
 public static void Hybrid()=>BuildTo("../Build/HybridTrial/Renderer/");
 static void BuildTo(string output){
  const string file="characterbridge-render.bundle";
  var paths=new[]{"Assets/Toon.shader","Assets/Portrait.shader"};
  foreach(var path in paths){
   var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);
   if(!shader||ShaderUtil.ShaderHasError(shader))throw new System.Exception(path);
  }
  Directory.CreateDirectory(output);
  var manifest=BuildPipeline.BuildAssetBundles(output,new[]{new AssetBundleBuild{assetBundleName=file,assetNames=paths}},
    BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.ForceRebuildAssetBundle|BuildAssetBundleOptions.StrictMode,BuildTarget.StandaloneWindows64);
  if(!manifest||manifest.GetAllDependencies(file).Length!=0)throw new System.Exception("Shared renderer dependencies");
  Debug.Log("PF SHARED PASS");
 }
}
