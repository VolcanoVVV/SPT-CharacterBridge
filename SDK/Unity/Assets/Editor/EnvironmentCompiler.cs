using System;
using System.IO;
using CharacterBridge;

internal static class EnvironmentCompiler {
 internal static bool Enabled(string root){
  string marker=root+"EnvironmentV1.enabled";
  if(!File.Exists(marker))return false;
  if(File.ReadAllText(marker).Trim()!="1")throw new InvalidDataException("CB503 不支持的环境接口版本");
  return true;
 }
 static string Hook(string source,string anchor,string replacement){
  if(!source.Contains(anchor))throw new InvalidDataException("CB503 缺少环境注入位置 "+anchor);
  return source.Replace(anchor,replacement);
 }
 internal static string Bind(string text,string pass,string root){
  if(text.Contains("\"CBWeather\""))throw new InvalidDataException("CB503 环境标签由编译器管理");
  text=Hook(text,"\"CBFoundation\"=","\"CBWeather\"=\"1\" \"CBFoundation\"=");
  text=Hook(text,"Properties {","Properties {\n  _CBWeatherReduction (\"环境减弱（雾、远景、积雪、预留）\",Vector)=(0,0,0,0)");
  string shared="#include \"Assets/CBWeatherV1.cginc\"\n";
  string style=root+"WeatherStyle.cginc";
  if(File.Exists(style)){
   string code=File.ReadAllText(style);
   if(System.Text.RegularExpressions.Regex.IsMatch(code,@"(?m)^\s*#\s*include"))
    throw new InvalidDataException("CB503 独立天气函数请使用单文件，不允许额外引用");
   shared="#define CB_CUSTOM_WEATHER_STYLE 1\n"+shared+code+"\n";
  }
  if(pass=="Toon"){
   const string forward="half4 forwardLook(VOut i):SV_Target{";
   text=Hook(text,forward,shared+"float4 _CBEnvPreviewPart1;\n"+forward);
   const string fog="UNITY_APPLY_FOG(i.fogCoord,c);";
   return Hook(text,fog,"if(_CBEnvView1.x==1){c=CBWeatherSurface(c,normalize(i.normal),_CBEnvPreviewPart1,1);}else{"+fog+"}");
  }
  const string scene="\"CBSceneResponse\"=\"2\"";
  text=Hook(text,scene,scene+" \"CBVisibility\"=\"1\" \"CBLighting\"=\"3\" \"CBLightRig\"=\"1\" \"CBLightModule\"=\"SharedV2\" \"CBEnvironment\"=\"1\"");
  // Import the verified receiver first. Its include guard suppresses the
  // default receiver in the unmodified legacy material and ink includes.
  string light=Hook(CBShaderIsolation.SceneSource(true),"#include \"Assets/Shared/SceneLightV3.cginc\"",CBShaderIsolation.AdaptiveSource());
  light=Hook(light,"half4 CBScenePixel(","half4 CBWeatherLit(");
  light=Hook(light,"half4 CBSceneInk(","half4 CBWeatherInk(");
  string header="#include \"UnityCG.cginc\"\n"+shared+light+@"
half4 CBScenePixel(half4 rgba,float3 wp,float3 n){
 return CBWeatherSurface(CBWeatherLit(rgba,wp,n),n,_CBReceiver,1);
}
half4 CBSceneInk(half4 rgba,float3 wp,float3 n){
 return CBWeatherSurface(CBWeatherInk(rgba,wp,n),n,float4(0,0,0,0),0);
}
";
  foreach(var name in new[]{"PortraitSurface","CBContour","ArtInk"}){
   string target="#include \"Assets/"+name+".cginc\"";
   text=Hook(text,target,header+target);
  }
  return text;
 }
}
