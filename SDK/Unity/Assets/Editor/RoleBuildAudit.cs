using System;
using System.IO;
using System.Linq;
using com.volcano.characterbridge;
using UnityEngine;
using UnityEditor;
public static class RoleBuildAudit {
 public static void Verify(){
  foreach(var file in new[]{"Assets/Toon.shader","Assets/Portrait.shader"}.Concat((Directory.Exists("Assets/Recipes")?Directory.GetFiles("Assets/Recipes","*.shader",SearchOption.AllDirectories):Array.Empty<string>()).Where(x=>x.Contains("Private")))){
   var shader=AssetDatabase.LoadAssetAtPath<Shader>(file.Replace('\\','/'));
   if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("Check shader "+file);
   Debug.Log("AUDIT Shader OK "+shader.name);
  }
  if(RoleModule.Find("NoSuchRole")!=null)throw new Exception("Unexpected provider");
  Debug.Log("AUDIT core editor pass");
 }
}

