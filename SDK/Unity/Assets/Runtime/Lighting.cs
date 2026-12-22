using System;
using UnityEngine;

namespace CharacterBridge {
// Paint-space gains are neutral at one. All angles are in degrees.
// A null rig keeps the original capture path, including old editor previews.
[Serializable]
public sealed class LightingRig {
 public bool legacy=true,sceneResponse=true;
 public float transition=.38f,roof=.92f;
 public float studioGain=1.19f,fill=.105f,key=.085f,rim=.065f,azimuth=-28,elevation=29,shadow=.72f;
 public float dayGain=1.06f,sky=1,sun=1,dayEdge=.038f;
 public bool adaptive=true,screenMeter=true;
 public float indirect=1,adaptation=1;
 public float minimumVisibility=.115f;
 public float shadeGain=.96f,bounce=.045f,lights=1;
 public Vector3 StudioAxis(Camera camera){
  return camera.transform.TransformDirection(Quaternion.Euler(elevation,-azimuth,0)*Vector3.back);
 }
 // A moon or a bright indoor point light must not turn the day rig on.
 // zenith < 0 means a non-EFT scene without a time provider.
 public static float SolarWindow(float zenith){
  return zenith<0?1:Mathf.SmoothStep(1,0,Mathf.InverseLerp(75,97,zenith));
 }
 // A roof removes the zenith. Open sides still admit diffuse light.
 // Integrate sky visibility separately from the directional shadow.
 internal static float SkyAccess(float cover,float enclosure,float roof){
  float strength=Mathf.Clamp01(roof/.92f);
  return RoofTransmission(cover,roof)*(1-strength*enclosure);
 }
 internal static float RoofTransmission(float cover,float roof){
  return 1-.78f*cover*roof;
 }
 // Gear is composited independently. Retain the native equipment pass when dark.
 internal static float GearVisibility(float lux)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.115f,lux));
 public static float Day(float zenith,float solarPower,float elevationY,float skyLuma){
  float time=SolarWindow(zenith);
  float direct=Mathf.Clamp01(solarPower)*Mathf.InverseLerp(-.04f,.25f,elevationY);
  return time*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.09f,.59f,direct+.96f*skyLuma));
 }
 public static float Approach(float from,float target,float dt,float seconds){
  if(seconds<=0)return target;
  return Mathf.Lerp(from,target,1-Mathf.Exp(-Mathf.Max(0,dt)/seconds));
 }
}
public sealed partial class Portrait {
 internal static LightingRig lighting;
 static float zenith=-1;
 static Color diffuseSky;
 static Color ValidRadiance(Color c){
  if(!(c.r>=0&&c.g>=0&&c.b>=0&&c.maxColorComponent<65504))return Color.black;
  c.a=1;
  return c;
 }
 // Some hosts render their own atmospheric scattering with black Unity
 // ambient probes. Sample the sky without the solar disc, never precipitation.
 public static void SetDaySky(float degrees,Color ambient,Color scatter){
  SetSunZenith(degrees);
  if(zenith<0||LightingRig.SolarWindow(zenith)<=0)return;
  var a=ValidRadiance(ambient);var b=ValidRadiance(scatter);
  float sum=a.grayscale+b.grayscale;
  if(sum<=1e-6f)return;
  var sample=Color.Lerp(a,b,b.grayscale/sum);
  // Soft limit for bright HDR skies. Preserve colour, with zero mapping
  // exactly to zero. A daytime direction alone cannot supply any energy.
  float lum=sample.grayscale;
  diffuseSky=sample*(LightingRig.SolarWindow(zenith)*.143f/(.062f+lum));
 }
 public static void SetLighting(LightingRig value){lighting=value;if(value==null)SetSunZenith(-1);}
 public static void SetSunZenith(float degrees){
  zenith=degrees>=0&&degrees<=180?degrees:-1;
  diffuseSky=Color.black;
 }
}
}
