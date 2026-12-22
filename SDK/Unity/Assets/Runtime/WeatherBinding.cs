using UnityEngine;
using UnityEngine.Rendering;
namespace CharacterBridge {
public sealed partial class Portrait {
 internal static Climate WeatherSample;
 internal static float FogGain=1,SnowGain=1,FarGain=1,FarStart=15,FarEnd=65;
 internal bool ReceivesWeather {get;private set;}
 // The version flag is zero for unbound, preview and sensor draws.
 internal struct WeatherVectors {
  internal Vector4 view,sky,land,air,tint;
  internal static readonly int View=Shader.PropertyToID("_CBEnvView1"),Sky=Shader.PropertyToID("_CBEnvSky1"),
   Land=Shader.PropertyToID("_CBEnvLand1"),Air=Shader.PropertyToID("_CBEnvAir1"),Tint=Shader.PropertyToID("_CBEnvTint1");
  internal static WeatherVectors Create(Climate sample,float meters,float roof,float enclosure,float snow,Color color){
   meters=Climate.Bound(meters,0,10000);roof=Climate.Unit(roof);enclosure=Climate.Unit(enclosure);
   return new WeatherVectors{
    view=new Vector4(1,meters,Climate.FogMix(sample.Fog,meters,enclosure,FogGain),
     Climate.Unit(Climate.DistanceMix(meters,FarStart,FarEnd)*FarGain)),
    sky=new Vector4(sample.Fog,sample.Rain,sample.Snow,sample.Terrain),
    land=new Vector4(roof,enclosure,Climate.Unit(snow*SnowGain),sample.Temperature),
    air=new Vector4(sample.WindX,sample.WindZ,sample.Day,sample.Cold?1:0),
    tint=new Vector4(Climate.Unit(color.r),Climate.Unit(color.g),Climate.Unit(color.b),
     (sample.Weather?1:0)+(sample.Season?2:0)+(sample.DaylightKnown?4:0))};
  }
  internal void Write(CommandBuffer buffer){
   buffer.SetGlobalVector(View,view);buffer.SetGlobalVector(Sky,sky);
   buffer.SetGlobalVector(Land,land);buffer.SetGlobalVector(Air,air);buffer.SetGlobalVector(Tint,tint);
  }
  internal void Preview(MaterialPropertyBlock block){
   block.SetVector(View,view);block.SetVector(Sky,sky);block.SetVector(Land,land);
   block.SetVector(Air,air);block.SetVector(Tint,tint);
  }
 }
#if UNITY_EDITOR
 public static void PreviewMaterial(MaterialPropertyBlock block,Material material){
  block.SetVector("_CBEnvPreviewPart1",RegionOf(material,-1));
 }
 public static void PreviewClimate(MaterialPropertyBlock block,float distance,float fog,float rain,
  float snow,float ground,float degrees,float roof,float enclosure,float seconds,float daylight,Color tint){
  var sample=Climate.Sample(true,true,snow>0,snow>0?snow:rain,fog,ground,degrees,0,0,daylight,1);
  float cover=Climate.Advance(0,sample,roof,seconds);
  WeatherVectors.Create(sample,distance,roof,enclosure,cover,tint).Preview(block);
  block.SetFloat("_Wet",sample.Rain*(1-roof));block.SetFloat("_RainAmount",sample.Rain*(1-roof));
 }
#endif
 static void BindWeather(Surface s,Camera cam,bool sensor){
  s.weather=default;
  if(sensor||s.preview||!s.skin||!cam)return;
  var scene=s.scene;
#if CB_CLIENT
  bool observer=API.Foundation.ObservesEnvironment(scene.Role);
  if(!s.receivesWeather&&!observer)return;
#else
  if(!s.receivesWeather)return;
#endif
  var climate=WeatherSample;
  var meters=Vector3.Distance(cam.transform.position,s.anchor?s.anchor.position:s.skin.bounds.center);
  float roof=scene.RoofWeight,closed=scene.EnclosureWeight;
  float cover=s.history.Step(climate,roof,Time.time,Time.frameCount);
  // Respect ambient brightness at night, including when the sky fog colour is white.
  var ambient=RenderSettings.ambientSkyColor;
  var color=RenderSettings.fog?RenderSettings.fogColor:ambient;
  if(QualitySettings.activeColorSpace==ColorSpace.Linear)color=color.linear;
  if(climate.DaylightKnown)color*=Mathf.Lerp(.065f,1,climate.Day);
  var v=WeatherVectors.Create(climate,meters,roof,closed,cover,color);
#if CB_CLIENT
  if(observer){
   var frame=new API.EnvironmentFrame(cam.GetInstanceID(),climate.Weather,climate.Season,climate.Cold,
    climate.DaylightKnown,s.receivesWeather,v.view.y,roof,closed,climate.Day,climate.Fog,climate.Rain,
    climate.Snow,climate.Terrain,climate.Temperature,climate.WindX,climate.WindZ);
   var response=new API.EnvironmentResponse(frame,v.view.z,v.view.w,v.land.z);
   if(API.Foundation.Respond(new API.Actor(scene.Role,s.skin.GetInstanceID(),false),ref response)){
    v.view.z=response.FogMix;v.view.w=response.FarMix;v.land.z=response.SnowCover;
   }
  }
#endif
  s.weather=v;
 }
}
}
