using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public sealed partial class Portrait {
 // One instance per tracked surface. Smooth the world-space illuminant only.
 // Rotating the head must never add lag in local coordinates.
 internal sealed class FaceLighting {
  static readonly int Axis=Shader.PropertyToID("_CBFaceKeyV1");
  static readonly int Fill=Shader.PropertyToID("_CBFaceEnergyV1");
  Vector3 direction,energy,winner,total;
  float best;
  bool ready,sensor;
  public void Invalidate()=>ready=false;
  public static void Clear(CommandBuffer cb){
   cb.SetGlobalVector(Axis,Vector4.zero);
   cb.SetGlobalVector(Fill,Vector4.zero);
  }
  public void Begin(Vector3 sun,Vector3 solar){
   winner=Vector3.up;best=0;total=Vector3.zero;
   Add(sun,solar,false);
  }
  public void Add(Vector3 ray,Vector3 rgb,bool broad){
   if(broad)total+=rgb; // A spot stays pixel-local, including its penumbra.
   float y=.23f*rgb.x+.68f*rgb.y+.09f*rgb.z;
   float score=y*(ready?1+.14f*Mathf.Max(0,Vector3.Dot(ray,direction)):1);
   if(score<=best||ray.sqrMagnitude<1e-6f)return;
   winner=ray.normalized;best=score;
  }
  internal Vector3 Direction=>direction;
  internal Vector3 Energy=>energy;
  internal void Step(float dt,bool reset,float transition,bool night){
   bool snap=reset||!ready||night!=sensor||transition<=0||dt<0||dt>1;
   if(best<.001f)winner=snap?Vector3.up:direction;
   float tau=Mathf.Clamp(transition,.055f,.24f);
   float t=snap?1:1-Mathf.Exp(-dt/tau);
   direction=snap?winner:Vector3.RotateTowards(direction,winner,Vector3.Angle(direction,winner)*Mathf.Deg2Rad*t,0).normalized;
   energy=Vector3.Lerp(energy,total,t);
   sensor=night;ready=true;
  }
  public void Write(CommandBuffer cb,float dt,bool reset,float transition,bool night){
   Step(dt,reset,transition,night);
   cb.SetGlobalVector(Axis,new Vector4(direction.x,direction.y,direction.z,1));
   cb.SetGlobalVector(Fill,new Vector4(energy.x,energy.y,energy.z,Mathf.Clamp01(best*10)));
  }
 }
}
}
