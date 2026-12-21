using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Rain=CBRenderModules.Rain;

public static class CBRenderModuleTests {
 static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
 static void Reject(Action action){
  try{action();}catch(InvalidDataException){return;}
  throw new InvalidDataException("Invalid module combination accepted");
 }
 public static CBStyleProfile.Look Game(string name)=>CBGameShader.Set(
  CBStyleProfile.Presets.Single(v=>v.name.EndsWith(name,StringComparison.Ordinal)),CBGameShader.Generation.Second);
 public static CBStyleProfile.Look Endfield(){
  var v=Game("终末地");
  v.ef25=v.ef26=v.ef27=v.ef28=v.ef30=v.ef31=v.ef40=v.ef41=v.ef42=v.ef43=true;
  return v;
 }
 public static void Run(){
  var wave=Game("鸣潮");
  var ef=Endfield();
  Require(CBRenderModules.Resolve(null).rain==Rain.Classic,"legacy");
  Require(CBRenderModules.Resolve(wave).rain==Rain.Classic,"wave fallback");
  Require(CBRenderModules.Resolve(ef).rain==Rain.EndfieldV1,"endfield fallback");
  ef.efLegacyRain=true;
  Require(!CBRenderModules.Resolve(ef).Anchors,"classic opt-out");
  ef.rainModule=Rain.EndfieldV1;
  Require(CBRenderModules.Resolve(ef).Anchors,"explicit preference");
  wave.rainModule=Rain.EndfieldV1;
  Reject(()=>CBRenderModules.Resolve(wave));
  wave.rainModule=(Rain)499;
  Reject(()=>CBRenderModules.Resolve(wave));
  wave.rainModule=Rain.Off;
  var saved=JsonUtility.ToJson(Game("鸣潮"));
  CBRenderModules.Wave25(wave);
  Reject(()=>CBRenderModules.Wave25(ef));
  Require(wave.wave25&&wave.finish.y==54&&wave.rainModule==Rain.Off&&JsonUtility.ToJson(Game("鸣潮"))==saved,"preset isolation");
  string Source(CBStyleProfile.Look v)=>CBStyleCompiler.ShaderSource("Portrait","CharacterBridge/ModuleTests/",false,v);
  string a=Source(wave);
  Require(a.Contains("CB_RAIN_OFF")&&!a.Contains("CB_MATERIAL_RAIN")&&!a.Contains("CB_EF43"),"wave dry");
  ef.lightModule=CBRenderModules.Light.SharedV2;
  Require(Source(ef).Contains("CB_SHARED_LIGHT_ONLY")&&!a.Contains("CB_SHARED_LIGHT_ONLY")&&a==Source(wave),"isolation");
  foreach(var original in CBStyleProfile.Presets){
   var v=CBGameShader.Set(original,CBGameShader.Generation.Second);
   var before=Source(v);
   v.rainModule=Rain.SharedV2;
   var wet=Source(v);
   Require(CBRenderModules.Resolve(v).Dynamic&&wet.Contains("CB_RAIN_SHARED")&&wet.Contains("CB_RAIN_V2"),"shared");
   Require(!before.Contains("CB_RAIN_SHARED")&&wet.Contains("#define CB_GAME_"+CBGameShader.Key(v)),"game lost");
   v.rainModule=Rain.Actor;
   var active=Source(v);
   Require(CBRenderModules.Resolve(v).Actor&&active.Contains("#define CB_ACTOR_RAIN")&&
       active.Contains("_CBRainDrops")&&active.Contains("_CBRainState")&&active.Contains("_CBRainSpawn")&&
       active.Contains("_CBRainOptics")&&active.Contains("_CBRainTraits")&&!wet.Contains("_CBRainOptics"),"actor rain interface");
   Require(!wet.Contains("#define CB_ACTOR_RAIN")&&!before.Contains("#define CB_ACTOR_RAIN"),"legacy rain changed");
   v.rainModule=Rain.Recipe;
   Require(Source(v)==before,"selection leak");
  }
  ef.rainModule=Rain.EndfieldV2;
  Require(CBRenderModules.Resolve(ef).Dynamic&&!Source(ef).Contains("CB_RAIN_SHARED"),"native arbitration");
  ef.rainModule=Rain.Actor;
  Require(Source(ef).Contains("#define CB_ACTOR_RAIN")&&!Source(ef).Contains("CB_RAIN_SHARED"),"native actor rain");
  wave.lightModule=CBRenderModules.Light.WaveV1;
  wave.sceneLight=true;
  Require(Source(wave).Contains("CB_HOST_WAVE_V1")&&Source(wave).Contains("HostV1/ArtInk.cginc"),"historical style lock");
  ef.lightModule=CBRenderModules.Light.WaveV1;
  Reject(()=>CBRenderModules.Resolve(ef));
  foreach(ActorWater.Finish finish in Enum.GetValues(typeof(ActorWater.Finish))){
   var p=ActorWater.Preset(finish);
   Require(p.optics.x>0&&p.spawn.x>=0&&p.spawn.z<=1,"preset "+finish);
   if(finish==ActorWater.Finish.Face)Require(p.optics.x==2&&p.optics.w==0,"face budget");
   if(finish==ActorWater.Finish.Skin)Require(p.optics.w==0&&p.spawn.x>0,"skin stains");
   if(finish==ActorWater.Finish.Knit||finish==ActorWater.Finish.Fur)
    Require(p.traits.x>0&&p.optics.w>0&&p.spawn.x==0,"fibre drops");
   if(finish==ActorWater.Finish.Off)Require(p.optics.x==3&&p.spawn.x==0,"off");
  }
  Debug.Log("CB MODULES PASS");
 }
}
