using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using System.Linq;
public static class BuildEdge {
 public static void Run(){
  const string path="Assets/EdgeResolve.shader";
  var s=AssetDatabase.LoadAssetAtPath<Shader>(path);
  if(!s||ShaderUtil.ShaderHasError(s))throw new Exception(string.Join(" ",ShaderUtil.GetShaderMessages(s).Select(m=>m.message)));
  var dir=Path.GetFullPath("../Edge");Directory.CreateDirectory(dir);
  var job=new AssetBundleBuild{assetBundleName="characterbridge-edge.bundle",assetNames=new[]{path}};
  var mf=BuildPipeline.BuildAssetBundles(dir,new[]{job},BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.ForceRebuildAssetBundle|BuildAssetBundleOptions.StrictMode,BuildTarget.StandaloneWindows64);
  if(!mf)throw new Exception("Edge build");
  var bundle=AssetBundle.LoadFromFile(Path.Combine(dir,job.assetBundleName));
  var shader=bundle.LoadAllAssets<Shader>().Single();
  if(!shader.isSupported||shader.name!=s.name)throw new Exception("Edge unsupported");
  Debug.Log("EF EDGE BUILT "+shader.name);bundle.Unload(true);
 }
}