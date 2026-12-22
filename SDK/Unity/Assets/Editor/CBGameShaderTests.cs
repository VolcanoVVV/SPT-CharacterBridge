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
 public static void Matrix(){MatrixImpl(false);}
 public static void RainMatrix(){CBRenderModuleTests.Run();MatrixImpl(true);}
 public static void ActorRainMatrix(){CBRenderModuleTests.Run();MatrixImpl(true,true);}
 public static void RestMatrix(){MatrixImpl(false,false,true);}
 static void MatrixImpl(bool rain,bool actor=false,bool stable=false){
  CBStyleTests.CheckStudio();CheckMaps();
  var games=new HashSet<string>();
  int pairs=0;
  string folder=stable?"Assets/CBGenerated/RestMatrix/":actor?"Assets/CBGenerated/ActorRainMatrix/":rain?"Assets/CBGenerated/RainMatrix/":"Assets/CBGenerated/Matrix/";
  Directory.CreateDirectory(folder);AssetDatabase.Refresh();
  foreach(var original in CBStyleProfile.Presets){
   Require(CBGameShader.Key(original)==null,"mutated legacy "+original.name);
   var v=CBGameShader.Set(original,CBGameShader.Generation.Second);
   if(rain)v.rainModule=actor?CBRenderModules.Rain.Actor:CBRenderModules.Rain.SharedV2;
   var key=CBGameShader.Key(v);
   Require(games.Add(key),"duplicate "+key);
   foreach(bool scene in new[]{true,false}){
    v.sceneLight=scene;
    foreach(var file in new[]{"Toon","Portrait"}){
     if(!scene&&file=="Toon")continue;
     var name=key+file+(scene?"":"NoScene");
     var path=folder+name+".shader";
     var prefix="Hidden/CBMatrix/"+name+"/";
     string src=CBStyleCompiler.ShaderSource(file,prefix,false,v,stable);
     Require(src.Contains("#define CB_GAME_"+key+" 1"),"missing specialization "+key);
     // Retired Endfield can still be inspected through the legacy draft.
     Require(!CBStyleCompiler.ShaderSource(file,prefix,original.endfield,original).Contains("CB_GENERATION_TWO"),"legacy leak");
     Require(src.Contains("#define CB_STUDIO_SCENE ")==(scene&&file=="Portrait"),"scene variant "+key);
     if(!File.Exists(path)||File.ReadAllText(path)!=src)File.WriteAllText(path,src);
     AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
     var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);
     int passCount=Compile(shader,key);
     var legacy=AssetDatabase.LoadAssetAtPath<Shader>("Assets/"+file+".shader");
     bool shell=key=="Endfield"&&file=="Portrait";
     Require(passCount==legacy.passCount+(shell?1:0),"pass count changed: "+name);
     var check=new Material(shader);
     int extra=check.FindPass("FibreShell");
     Require((check.GetTag("CBRest",false)=="Color32F")==stable,"Rest tag "+name);
     Object.DestroyImmediate(check);
     Require(shell==(extra>=0),"shell pass: "+name);
     for(int i=0;i<legacy.passCount;i++){
      var tag=new UnityEngine.Rendering.ShaderTagId("LightMode");
      Require(legacy.FindPassTagValue(i,tag).Equals(shader.FindPassTagValue(shell&&i>=extra?i+1:i,tag)),"light mode: "+name);
     }
     Debug.Log("CB2 SHADER "+name+" passes="+passCount);
    }
    pairs++;
   }
  }
  Require(games.Count==7&&pairs==14,"Incomplete shader matrix");
  Debug.Log("CB2 MATRIX PASS games="+games.Count+" scene_pairs="+pairs+" stable="+stable);
 }
}
