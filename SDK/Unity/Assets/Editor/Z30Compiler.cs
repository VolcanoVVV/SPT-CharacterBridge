using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Opt-in PMX branch. Never patch an artist's existing private files.
internal static class Z30Compiler {
 const string Source="ShaderSources/Games/Zenless/3.0/";
 public static string Recipe(string id)=>"Assets/Recipes/"+id+"/Zenless30.json";
 public static string FaceRecipe(string id)=>Path.GetDirectoryName(Recipe(id))+"/Zenless40.json";
 public static bool FaceEnabled(string id)=>File.Exists(FaceRecipe(id));
 public static string Version(string id)=>FaceEnabled(id)?"4.0":"3.0";
 public static bool Enabled(string id){
  if(FaceEnabled(id)&&!File.Exists(Recipe(id)))throw new InvalidDataException("Zenless40 requires Zenless30 material settings "+id);
  return File.Exists(Recipe(id));
 }
 public static string PathFor(string id,string pass)=>(FaceEnabled(id)?"Assets/CBGenerated/Zenless40/":"Assets/CBGenerated/Zenless30/")+id+"/"+pass+".shader";
 static string Once(string text,string from,string to){
  int i=text.IndexOf(from,StringComparison.Ordinal);
  if(i<0||text.LastIndexOf(from,StringComparison.Ordinal)!=i)throw new InvalidDataException("Zenless 3.0 Host1 接口变更 "+from);
  return text.Replace(from,to);
 }
 internal static string Adapt(string file,string src){
  switch(file){
   case "Palette.cginc":
    // Unity scans includes even in inactive branches. Keep the PMX palette
    // independent from the entire Studio/Gen2 game dispatch tree.
    src=Once(src,"#include \"Assets/CBStyles/Surface.cginc\"","#error Zenless30 requires PMX");
    src=Once(src,"sampler2D _View;","Texture2D _View; SamplerState sampler_View;");
    src=Once(src,"tex2Dlod(_View,float4(uv,0,0))","_View.SampleLevel(sampler_View,uv,0)");
    return Once(src,"tex2Dlod(_View,float4(uv+float2(1./33.,0),0,0))","_View.SampleLevel(sampler_View,uv+float2(1./33.,0),0)");
   case "PortraitSurface.cginc":
    return Once(src,"CBZenFaceContact(i.rest.xyz),saturate(_CBPlay.y));",
      "CBZenFaceContact(i.rest.xyz),saturate(_CBPlay.y));\n     else if(_CBPlay.x==4)occlusion*=lerp(1.,CBZenSkinContact(n,_CBSelfLight),saturate(_CBPlay.y));");
   case "ArtInk.cginc":
    src=Once(src,"sampler2D _MainTex;","sampler2D _MainTex;\nsampler2D _Z30M;");
    return Once(src,"ink=lerp(ink,_CBInkFixed.rgb,_CBInkFixed.w);",
     "float zoneId=min(4.,floor(saturate(tex2D(_Z30M,i.uv).r)*5));\n"+
     " ink*=zoneId<1?half3(1.14,.90,.92):zoneId<2?half3(.90,.96,1.09):zoneId<3?half3(.91,.88,.98):zoneId<4?half3(.79,.85,.99):half3(1.06,.87,1.04);\n"+
     " ink=lerp(ink,_CBInkFixed.rgb,_CBInkFixed.w);");
  }
  return src;
 }
 internal static void CheckIsolation(){
  foreach(var pass in new[]{"Toon","Portrait"}){
   string Probe(string changed){
    var graph=new CBShaderIsolation("Zenless",(file,body)=>{
     if(file.StartsWith("CBStyles/Gen2/",StringComparison.Ordinal)||file=="CBStyles/Surface.cginc")
      throw new InvalidDataException("Zenless 3.0 引用了工作室着色 "+file);
     return Adapt(file,file==changed?body+"\n// mutation":body);
    },zen30:true);
    return graph.Bind(graph.Template(pass),false);
   }
   var stable=Probe("");
   if(Probe("Zenless30.cginc")==stable||Probe("CBStyles/Gen2/Zenless.cginc")!=stable)
    throw new InvalidDataException("Zenless 3.0 版本隔离失效 "+pass);
  }
  Debug.Log("Z30 ISOLATION PASS Toon Portrait");
 }
 public static string Generate(string id,string pass,bool write){
  if(!Regex.IsMatch(id,"^[A-Za-z0-9]+$")||(pass!="Toon"&&pass!="Portrait"))throw new InvalidDataException(id);
  bool face=FaceEnabled(id);
  var isolation=new CBShaderIsolation("Zenless",Adapt,zen30:true,zen40:face,restV2:CBRestStream.Enabled(id),light3:pass=="Portrait"&&face&&File.Exists("Assets/Recipes/"+id+"/Lighting30.enabled"));
  var text=isolation.Template(pass);
  text=Once(text,"Shader \"CharacterBridge/"+pass+"\"","Shader \"CharacterBridge/Role/"+id+"/"+pass+"\"");
  text=Once(text," Properties {"," Properties {\n"+File.ReadAllText(Source+"Properties.txt").TrimEnd());
  text=text.Replace("Tags {\"RenderType\"","Tags {\"CBGameShader\"=\"Zenless\" \"CBZenlessShader\"=\"3.0\" \"RenderType\"")
           .Replace("#pragma target 3.0","#pragma target 3.5");
  if(face){
   text=text.Replace("\"CBZenlessShader\"=\"3.0\"","\"CBZenlessShader\"=\"4.0\" \"CBFaceLighting\"=\"1\"");
   text=Once(text," Properties {"," Properties {\n"+File.ReadAllText("ShaderSources/Games/Zenless/4.0/Properties.txt").TrimEnd());
  }
  if(pass=="Portrait")text=Once(text,"return keep.xxxx;",
    "if(_Z30Layer.y>1.5)keep*=lerp(.72,1.,_Z30A.Sample(z30_linear_repeat_sampler,i.uv.xy).r);\n    return keep.xxxx;");
  return isolation.Bind(text,write);
 }
 public static void Prepare(string id){
  if(CBStyleCompiler.Active(id)||!File.Exists("../Input/"+id+"/Performance.json"))
   throw new InvalidDataException("Zenless30 仅支持独立 PMX 表演配方，不能与工作室风格同时启用");
  foreach(string pass in new[]{"Toon","Portrait"}){
   var path=PathFor(id,pass);
   var src=Generate(id,pass,true);
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   if(!File.Exists(path)||File.ReadAllText(path)!=src)File.WriteAllText(path,src);
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
   var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);
   if(!shader||!shader.isSupported||ShaderUtil.ShaderHasError(shader)||shader.FindPropertyIndex("_Z30M")<0)
    throw new InvalidDataException(path+" "+(shader?string.Join("\n",ShaderUtil.GetShaderMessages(shader).Select(x=>x.file+":"+x.line+" "+x.message)):"missing"));
  }
 }
}
