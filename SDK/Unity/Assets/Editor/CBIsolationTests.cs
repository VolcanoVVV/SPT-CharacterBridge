using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class CBIsolationTests {
 static void Check(bool valid,string message){
  if(!valid)throw new InvalidDataException("Shader isolation: "+message);
 }
 [MenuItem("CharacterBridge/检查工具/游戏着色隔离")]
 public static void Run(){
  var games=CBStyleProfile.Presets.Select(p=>CBGameShader.Key(CBGameShader.Set(p,CBGameShader.Generation.Second))).ToArray();
  var supported=new[]{"Genshin","Honkai3","StarRail","Zenless","WutheringWaves","Endfield","Neverness"};
  Check(games.Length==supported.Length&&new HashSet<string>(games).SetEquals(supported),"game catalog");
  Reject(()=>new CBShaderIsolation("UnknownGame"));
  var old=CBStyleProfile.Presets[0].Copy();old.name="UnknownGame";
  Reject(()=>CBGameShader.Set(old,CBGameShader.Generation.Second));
  const string probe="#include \"Assets/PortraitSurface.cginc\"\n#include \"Assets/ArtInk.cginc\"";
  foreach(string extra in new[]{"<other.cginc>","FILE","\"../Other.cginc\"","\"Assets/CBStyles/Gen2/Genshin.cginc\""})
   Reject(()=>new CBShaderIsolation("Endfield").Bind(probe+"\n#include "+extra,false));
  var five=new Dictionary<string,string>();
  new CBShaderIsolation("Endfield",(path,body)=>five[path]=body,true).Bind(probe,false);
  var entry=five["CBStyles/Surface.cginc"];
  Check(entry.Contains("EF50Material")&&!entry.Contains("CBStudioLight")&&!entry.Contains("CBStudioFinish")&&!entry.Contains("a.shaded"),"generic colour path");
  foreach(string game in games){
   var reached=new HashSet<string>();
   string dispatch=null;
   string baseline=new CBShaderIsolation(game,(path,body)=>{reached.Add(path);if(path=="CBStyles/Gen2/Dispatch.cginc")dispatch=body;return body;}).Bind(probe,false);
   Check(dispatch!=null&&dispatch.Contains("CB_GAME_"+game+")")&&
    dispatch.Substring(0,dispatch.IndexOf("#else",StringComparison.Ordinal)).Split(new[]{"CB_GAME_"},StringSplitOptions.None).Length==2,"unpruned dispatch "+game);
   foreach(string key in games){
    var file="CBStyles/Gen2/"+key+".cginc";
    Check(reached.Contains(file)==(key==game),game+" imports "+key);
    string next=new CBShaderIsolation(game,(path,body)=>path==file?body+"\n// mutation":body).Bind(probe,false);
    Check((next!=baseline)==(key==game),game+" affected by "+key);
   }
   Check(reached.Contains("CBStyles/Gen2/EF41.cginc")==(game=="Endfield"),game+" EF");
   Check(reached.Contains("CBStyles/Gen2/Wave25.cginc")==(game=="WutheringWaves"),game+" Wave");
  }
  Debug.Log("ISOLATION PASS "+games.Length*games.Length+" dependency mutations");
  Z30Compiler.CheckIsolation();
  CBRenderModuleTests.Run();
  CBGameShaderTests.Matrix();
  EF25Tests.CheckAll();
  Endfield50();
  Debug.Log("ISOLATION MATRIX PASS");
 }
 static void Reject(Action attempt){
  try{attempt();}catch(InvalidDataException){return;}
  throw new InvalidDataException("Rejected input was accepted");
 }
 [MenuItem("CharacterBridge/检查工具/终末地 5.0 编译与输入")]
 public static void Endfield50(){
  var bad=CBRenderModuleTests.Game("鸣潮");bad.ef50=true;
  Reject(()=>CBRenderModules.Resolve(bad));
  var v=CBRenderModuleTests.Endfield();
  Reject(()=>CBStyleCompiler.ShaderSource("Toon","Hidden/Legacy/",false,CBGameShader.Set(v,CBGameShader.Generation.Legacy)));
  string Source()=>CBStyleCompiler.ShaderSource("Portrait","Hidden/Version/",false,v);
  string baseline=Source();
  v.ef50=true;
  var data=new Texture2D(4,4,TextureFormat.RGBA32,false,true);
  var srgb=new Texture2D(4,4,TextureFormat.RGBA32,false,false);
  try{
   foreach(bool active in new[]{true,false}){
    v.sceneLight=active;
    v.rainModule=active?CBRenderModules.Rain.Actor:CBRenderModules.Rain.Off;
    CBStyleCompiler.Prepare("Preview",true,v);
    foreach(string file in new[]{"Toon","Portrait"}){
     var sh=CBStyleCompiler.LoadDraft(file,v);
     var m=new Material(sh);
     try{
      for(int j=0;j<m.passCount;j++)ShaderUtil.CompilePass(m,j,true);
      Check(sh.isSupported&&!ShaderUtil.ShaderHasError(sh),sh.name);
      Check(m.GetTag("CBEndfieldVersion",false)=="4.3"&&m.GetTag("CBEndfieldShader",false)=="5.0","ABI");
      var slot=new CBStyleProfile.Slot();
      void Assign()=>EF50Studio.Assign(m,v,slot);
      m.SetVector("_EFRegion",new Vector4(6,0,0,0));
      foreach(EF50Studio.Layer layer in Enum.GetValues(typeof(EF50Studio.Layer))){
       slot.ef50Layer=layer;Assign();
       Check(m.GetVector("_EF50Flags").x==(int)layer,"layer "+layer);
      }
      slot.ef50Layer=EF50Studio.Layer.Auto;
      slot.ef50Split=true;Reject(Assign);
      m.SetVector("_EFRegion",new Vector4(3,0,0,0));
      m.SetFloat("_Strength",1);m.SetTexture("_NormalXY",srgb);Reject(Assign);
      m.SetTexture("_NormalXY",data);Assign();
      Check(m.GetVector("_EF50Input")==new Vector4(1,0,0,0),"HN");
      slot.ef50Split=false;slot.ef50Sdf=true;Reject(Assign);
      m.SetVector("_EFRegion",new Vector4(1,0,0,0));
      slot.layout=CBStyleProfile.Layout.FaceSDF;m.SetTexture("_CBPacked",data);
      slot.ef50Mask=srgb;Reject(Assign);
      slot.ef50Mask=slot.ef50Highlight=data;Assign();
      Check(m.GetVector("_EF50Input")==new Vector4(0,1,1,1),"face");
      v.ef50Mix.x=float.NaN;Reject(Assign);v.ef50Mix=Vector4.one;
     }finally{UnityEngine.Object.DestroyImmediate(m);}
    }
   }
   v.ef50=false;v.sceneLight=CBRenderModuleTests.Endfield().sceneLight;v.rainModule=CBRenderModules.Rain.Recipe;
   Check(Source()==baseline,"4.3 changed after 5.0");
   Debug.Log("EF50 SELF PASS");
  }finally{UnityEngine.Object.DestroyImmediate(data);UnityEngine.Object.DestroyImmediate(srgb);}
 }
}
