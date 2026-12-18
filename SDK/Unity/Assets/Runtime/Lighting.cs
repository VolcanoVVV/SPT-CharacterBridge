using System;
using UnityEngine;

namespace com.volcano.characterbridge {
// Paint-space gains are neutral at one. All angles are in degrees.
// A null rig keeps the original capture path, including old editor previews.
[Serializable]
public sealed class LightingRig {
 public bool legacy=true,sceneResponse=true;
 public float transition=.38f,roof=.92f;
 public float studioGain=1.19f,fill=.105f,key=.085f,rim=.065f,azimuth=-28,elevation=29,shadow=.72f;
 public float dayGain=1.06f,sky=1,sun=1,dayEdge=.038f;
 public float shadeGain=.96f,bounce=.045f,lights=1;
 public Vector3 StudioAxis(Camera camera){
  return camera.transform.TransformDirection(Quaternion.Euler(elevation,-azimuth,0)*Vector3.back);
 }
 // A moon or a bright indoor point light must not turn the day rig on.
 // zenith < 0 means a non-EFT scene without a time provider.
 public static float Day(float zenith,float solarPower,float elevationY,float skyLuma){
  float time=zenith<0?1:Mathf.SmoothStep(1,0,Mathf.InverseLerp(75,97,zenith));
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
 public static void SetLighting(LightingRig value){lighting=value;if(value==null)zenith=-1;}
 public static void SetSunZenith(float degrees){
  zenith=degrees>=0&&degrees<=180?degrees:-1;
 }
}
}
