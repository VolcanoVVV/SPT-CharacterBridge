using UnityEngine;

namespace com.volcano.characterbridge {
// One state per animated clone. Projected distance protects zoomed views.
// Rendering uses the actual draw camera, never the previous camera's tier.
public sealed class CharacterDetail {
 public enum Level { Full, Medium, Far }
 public Level Tier {get;private set;}
 float accumulated;
 public static float Distance(Camera camera,Vector3 point){
  if(!camera||camera.orthographic)return 0;
  float zoom=Mathf.Min(1,1.732051f/Mathf.Max(.01f,Mathf.Abs(camera.projectionMatrix.m11)));
  return Vector3.Distance(camera.transform.position,point)*zoom;
 }
 public static float Fade(float d,float start,float end)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,d));
 public float Advance(float distance,float dt){
  // 2 m and 4 m hysteresis prevent repeated resets near the cutoffs.
  if(distance>=(Tier==Level.Far?24f:28f))Tier=Level.Far;
  else if(distance>=(Tier==Level.Full?12f:10f))Tier=Level.Medium;
  else Tier=Level.Full;
  if(Tier!=Level.Medium){accumulated=0;return Tier==Level.Full?dt:0;}
  accumulated+=dt;
  if(accumulated+1e-6f<1f/30)return 0;
  float step=accumulated;accumulated=0;
  return step;
 }
}
}

