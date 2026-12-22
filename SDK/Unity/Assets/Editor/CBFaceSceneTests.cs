using System;
using System.IO;
using System.Linq;
using UnityEngine;
using CharacterBridge;
using UnityEditor;
using Object=UnityEngine.Object;

// Check the compiler and deliberately regress a feature or pass. No local role inputs.
public static class CBFaceSceneTests {
 static void Require(bool ok,string name){if(!ok)throw new InvalidDataException(name);}
 static void Reject(Action f,string name){
  try{f();}catch(InvalidDataException){return;}
  throw new Exception("Accepted invalid face receiver "+name);
 }
 public static void Run(){
  FaceLightingTests.Run();
  Lighting3Tests.Run();
  int count=0;
  foreach(var preset in CBStyleProfile.Presets){
   var v=CBGameShader.Set(preset,CBGameShader.Generation.Second);
   string key=CBGameShader.Key(v);
   if(key=="Endfield"||key==null)continue;
   string Code(string pass)=>CBStyleCompiler.ShaderSource(pass,"Hidden/Test/",false,v);
   var plain=Code("Portrait");
   bool native=key=="Genshin"||key=="Honkai3"||key=="StarRail";
   string owner=native?"Game":key=="WutheringWaves"?"WaveOrShared":"Shared";
   Require(!plain.Contains("CBFaceProvider"),"legacy metadata "+key);
   Require(CBFacePriority.WavePart(key,true,false,true,true)==(key=="WutheringWaves"?1:0),"skin "+key);
   Require(CBFacePriority.WavePart(key,false,true,true,true)==2,"sclera "+key);
   Require(CBFacePriority.WavePart(key,true,false,false,true)==0,"no wave "+key);
   v.faceShadow2=true;
   v.sceneLight=false;
   var disabled=Code("Portrait");
   Require(disabled.Contains("\"CBFaceProvider\"=\""+owner+"\"")&&disabled.Contains("\"CBFaceShadow\"=\"2\"")!=native,"unlit provider "+key);
   Require(!disabled.Contains("CBFaceLighting")&&!disabled.Contains("CBLighting"),"unlit "+key);
   v.sceneLight=true;
   foreach(bool nte in key=="Neverness"?new[]{false,true}:new[]{false}){
    v.faceShadow2=!nte;v.nte3=nte;
    var source=Code("Portrait");
    foreach(var generated in new[]{source,Code("Toon")}){
     Require(generated.Contains("\"CBFaceProvider\"=\""+owner+"\"")&&generated.Contains("\"CBFaceShadow\"=\"2\"")!=native,"provider "+key);
    }
    Require(source.Contains("\"CBFaceLighting\"=\"1\"")&&source.Contains("\"CBLighting\"=\"3\"")&&!Code("Toon").Contains("CBFaceLighting"),key);
    CBStyleCompiler.Prepare("Preview",true,v);
    var sh=CBStyleCompiler.LoadDraft("Portrait",v);
    var m=new Material(sh);
    try{
     CBFaceScene.Validate(true,m);
     CBFacePriority.Validate(m,v);
     m.SetOverrideTag("CBFaceProvider","invalid");
     Reject(()=>CBFacePriority.Validate(m,v),"provider");
     m.SetOverrideTag("CBFaceProvider","");
     foreach(var tag in new[]{"CBFaceLighting","CBLighting","CBSceneResponse","CBVisibility"}){
      m.SetOverrideTag(tag,"bad");Reject(()=>CBFaceScene.Validate(true,m),tag);m.SetOverrideTag(tag,"");
     }
     m.SetOverrideTag("CBEnvironment","1");m.SetOverrideTag("CBLightRig","1");
     CBFaceScene.Validate(true,m,PackageContract.Create("Test",new[]{"Portrait","Lighting3"}));
     Reject(()=>CBFaceScene.Validate(true,m,PackageContract.Create("Test",new[]{"Portrait"})),"Lighting3 feature");
     for(int pass=0;pass<m.passCount;pass++)ShaderUtil.CompilePass(m,pass,true);
     Require(!ShaderUtil.ShaderHasError(sh)&&sh.isSupported,key+" compile "+string.Join(";",ShaderUtil.GetShaderMessages(sh).Select(x=>x.message)));
    }finally{Object.DestroyImmediate(m);}
    Debug.Log("CHECK FaceScene PASS "+key+" NTE="+nte);
    count++;
   }
   v.nte3=v.faceShadow2=false;v.sceneLight=preset.sceneLight;
   Require(plain==Code("Portrait"),"legacy isolation "+key);
  }
  Require(count>1,"empty");
  Debug.Log("CHECK FaceScene matrix PASS "+count);
 }
}
