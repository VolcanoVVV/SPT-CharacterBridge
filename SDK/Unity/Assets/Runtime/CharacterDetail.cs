using UnityEngine;

namespace CharacterBridge {
 // Explicit opt-in only. Use real frame deltas, never a batched spring step.
 // Retain High coverage even while saving the third relaxation pass.
 internal struct ContactBudget {
  bool reduced;
  float elapsed;
  internal bool Update(float dt,bool enabled){
   if(!enabled){this=default;return false;}
   if(!(dt>0 && dt<.12f)){elapsed=0;return reduced;}
   bool sustained=reduced?dt<1f/55:dt>1f/44;
   elapsed=sustained?elapsed+dt:0;
   if(elapsed>=(reduced?1.5f:.65f)){reduced=!reduced;elapsed=0;}
   return reduced;
  }
 }

// One state per animated clone. Projected distance protects zoomed views.
// Rendering uses the actual draw camera, never the previous camera's tier.
public sealed class CharacterDetail {
 public enum Level { Full, Medium, Far }
 public Level Tier {get;private set;}
 float accumulated;
 // Map streaming can stall menu cameras for hundreds of milliseconds.
 // Advance the visible preview by a bounded step and discard the backlog.
 // Do not intercept the explicit wake step, the teleport test or raid time.
 internal static float PresentationDelta(bool preview,float dt)=>preview?Mathf.Min(dt,.05f):dt;
 internal static bool LoadingTarget(string name,int w,int h){
  const string prefix="Camera_timehascome";
  if(string.IsNullOrEmpty(name)||!name.StartsWith(prefix,System.StringComparison.OrdinalIgnoreCase))return false;
  for(int i=prefix.Length;i<name.Length;i++)if(name[i]<'0'||name[i]>'9')return false;
  return w>0&&h>0;
 }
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
