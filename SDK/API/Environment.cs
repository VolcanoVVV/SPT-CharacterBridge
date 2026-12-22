using System;
namespace CharacterBridge.API {
 // V1. A render observation is camera-specific, never a simulation tick.
 public readonly struct EnvironmentFrame {
  public readonly int Camera;
  public readonly bool WeatherAvailable,SeasonAvailable,WinterPrecipitation,DaylightAvailable,ShaderEnabled;
  public readonly float DistanceMeters,Roof,Enclosure,Daylight,Fog,Rain,Snow,GroundSnow,TemperatureC,WindX,WindZ;
  internal EnvironmentFrame(int camera,bool weather,bool season,bool cold,bool sun,bool shader,float distance,
    float roof,float enclosure,float daylight,float fog,float rain,float snow,float ground,float temperature,float x,float z){
   Camera=camera;WeatherAvailable=weather;SeasonAvailable=season;WinterPrecipitation=cold;
   DaylightAvailable=sun;ShaderEnabled=shader;DistanceMeters=distance;Roof=roof;Enclosure=enclosure;
   Daylight=daylight;Fog=fog;Rain=rain;Snow=snow;GroundSnow=ground;TemperatureC=temperature;WindX=x;WindZ=z;
  }
 }
 public struct EnvironmentResponse {
  public readonly EnvironmentFrame Frame;
  public float FogMix,FarMix,SnowCover;
  internal EnvironmentResponse(EnvironmentFrame frame,float fog,float far,float snow){
   Frame=frame;FogMix=fog;FarMix=far;SnowCover=snow;
  }
 }
 public static partial class Foundation {
  public const int EnvironmentVersion=1;
  static readonly Channel<EnvironmentResponse> ClimateChannel=new Channel<EnvironmentResponse>(
   x=>In(x.FogMix,1)&&In(x.FarMix,1)&&In(x.SnowCover,1));
  public static IDisposable OnEnvironment(string id,Adjust<EnvironmentResponse> handler)=>ClimateChannel.Add(id,handler);
  internal static bool ObservesEnvironment(string id)=>ClimateChannel.Has(id);
  internal static bool Respond(Actor actor,ref EnvironmentResponse value)=>ClimateChannel.Apply(actor,ref value);
 }
}
