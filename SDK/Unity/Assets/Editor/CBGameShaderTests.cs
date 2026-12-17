using System;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using Object=UnityEngine.Object;

// Checks the actual shader pair that the exporter writes, not just its preview.
public static class CBGameShaderTests {
 static void Require(bool ok,string msg){if(!ok)throw new InvalidDataException(msg);}
 static int Compile(Shader shader,string key){
  var mat=new Material(shader);
  try{
   if(key!=null)Require(mat.GetTag("CBGameShader",false)==key,"wrong game tag "+key);
   int count=mat.passCount;
   for(int pass=0;pass<count;pass++)ShaderUtil.CompilePass(mat,pass,true);
   Require(shader.isSupported&&!ShaderUtil.ShaderHasError(shader)&&count>0,
    key+" "+shader.name+" "+string.Join(" / ",ShaderUtil.GetShaderMessages(shader).Select(m=>m.file+" "+m.line+" "+m.message)));
   return count;
  }finally{Object.DestroyImmediate(mat);}
 }
 static void CheckMaps(){
  var input=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
  var mesh=new Mesh();
  try{
   input.SetPixels(Enumerable.Repeat(new Color(.25f,0,0,1),4).ToArray());input.Apply();
   var packed=CBGameMaps.Pack(new[]{null,input,null,null},new Vector4(.2f,.9f,.65f,.37f));
   var png=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
   try{
    png.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(packed)));
    Color c=png.GetPixel(0,0);
    Require(!packed.isDataSRGB&&Mathf.Abs(c.g-.25f)<.01f&&Mathf.Abs(c.a-.37f)<.01f,"RGBA packing");
   }finally{Object.DestroyImmediate(png);}
   var ramp=CBGameMaps.Ramp(new Gradient(),new Gradient(),true,Enumerable.Repeat(Color.white,5).ToArray());
   Require(ramp.width==256&&ramp.height==20&&ramp.mipmapCount==1&&ramp.isDataSRGB,"atlas");
   mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.up};
   mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up};
   mesh.normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward};
   mesh.triangles=new[]{0,1,2};
   var tex=CBGameMaps.Face(mesh,0,64);
   Require(!tex.isDataSRGB&&tex==CBGameMaps.Face(mesh,0,64),"face map cache");
   Debug.Log("CB2 MAPS PASS control, ramp, face");
  }finally{Object.DestroyImmediate(input);Object.DestroyImmediate(mesh);}
 }
 [MenuItem("CharacterBridge/检查工具/二代游戏着色器矩阵")]
 public static void Matrix(){
  CBStyleTests.CheckStudio();CheckMaps();
  var games=new HashSet<string>();
  int pairs=0;
  string folder="Assets/CBGenerated/Matrix/";
  Directory.CreateDirectory(folder);AssetDatabase.Refresh();
  foreach(var original in CBStyleProfile.Presets){
   Require(CBGameShader.Key(original)==null,"mutated legacy "+original.name);
   var v=CBGameShader.Set(original,CBGameShader.Generation.Second);
   var key=CBGameShader.Key(v);
   Require(games.Add(key),"duplicate "+key);
   foreach(bool scene in new[]{true,false}){
    v.sceneLight=scene;
    foreach(var file in new[]{"Toon","Portrait"}){
     if(!scene&&file=="Toon")continue;
     var name=key+file+(scene?"":"NoScene");
     var path=folder+name+".shader";
     var prefix="Hidden/CBMatrix/"+name+"/";
     string src=CBStyleCompiler.ShaderSource(file,prefix,false,v);
     Require(src.Contains("#define CB_GAME_"+key+" 1"),"missing specialization "+key);
     Require(!CBStyleCompiler.ShaderSource(file,prefix,false,original).Contains("CB_GENERATION_TWO"),"legacy leak");
     Require(src.Contains("#define CB_STUDIO_SCENE ")==(scene&&file=="Portrait"),"scene variant "+key);
     if(!File.Exists(path)||File.ReadAllText(path)!=src)File.WriteAllText(path,src);
     AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
     var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);
     int passCount=Compile(shader,key);
     var legacy=AssetDatabase.LoadAssetAtPath<Shader>("Assets/"+file+".shader");
     Require(passCount==legacy.passCount,"pass count changed: "+name);
     for(int i=0;i<passCount;i++)Require(legacy.FindPassTagValue(i,new UnityEngine.Rendering.ShaderTagId("LightMode")).Equals(shader.FindPassTagValue(i,new UnityEngine.Rendering.ShaderTagId("LightMode"))),"light mode: "+name);
     Debug.Log("CB2 SHADER "+name+" passes="+passCount);
    }
    pairs++;
   }
  }
  Debug.Log("CB2 MATRIX PASS games="+games.Count+" scene_pairs="+pairs);
 }
}
