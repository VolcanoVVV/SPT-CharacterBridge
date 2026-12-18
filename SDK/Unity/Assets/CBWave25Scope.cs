#if UNITY_EDITOR
using System;
using UnityEngine;
namespace com.volcano.characterbridge {
public sealed partial class Portrait {
 // Preview-only guard. Never part of the client assembly.
 public sealed class WavePreviewState:IDisposable {
  readonly LightingRig previous=lighting;
  readonly float sun=zenith,transmission=Transmission,ink=LineStrength;
  readonly Vector4 range=inkCurve;
  readonly Vector4 style=Shader.GetGlobalVector("_CBStyleSwitch");
  public void Dispose(){
   inkCurve=range;SetLighting(previous);SetSunZenith(sun);SetIllustration(transmission,ink);
   Shader.SetGlobalVector("_CBStyleSwitch",style);
  }
 }
}
}
#endif
