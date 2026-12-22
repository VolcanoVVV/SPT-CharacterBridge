using UnityEngine;
using UnityEditor;
using System.IO;
public static class LibraryBuild {
 public const string FileName="characterbridge-library.bundle";
 public static AssetBundleBuild Entry=>new AssetBundleBuild{assetBundleName=FileName,assetNames=new[]{"Assets/LibraryBlur.shader"}};
 public static void Run(){
  const string output="../Research064/Library/";
  Directory.CreateDirectory(output);Directory.CreateDirectory("../Build/ClientResources/");
  var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/LibraryBlur.shader");
  if(!shader||ShaderUtil.ShaderHasError(shader))throw new System.Exception("Library shader");
  var result=BuildPipeline.BuildAssetBundles(output,new[]{Entry},BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode,BuildTarget.StandaloneWindows64);
  if(!result||result.GetAllDependencies(FileName).Length!=0)throw new System.Exception("Library build failed");
  File.Copy(output+FileName,"../Build/ClientResources/"+FileName,true);
  Debug.Log("PF LIBRARY BUILD PASS");
 }
}
