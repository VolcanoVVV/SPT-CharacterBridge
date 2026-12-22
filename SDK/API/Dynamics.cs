using System;
namespace CharacterBridge.API {
 public struct Dynamics {
  public readonly float Seconds;
  public readonly bool Reset;
  public readonly int Joints;
  public float Hair,Cloth,Accessories,FrequencyScale,DampingScale;
  internal Dynamics(float dt,bool reset,int count,float hair,float cloth,float accessories){
   Seconds=dt;Reset=reset;Joints=count;Hair=hair;Cloth=cloth;Accessories=accessories;FrequencyScale=DampingScale=1;
  }
 }
 // World-space metres. Position is relative to this joint's pivot. The host
 // always applies collision, length and angular constraints after this callback.
 public struct SpringTip {
  public readonly string Bone;
  public readonly float Seconds,Length,TargetX,TargetY,TargetZ;
  public float X,Y,Z,Vx,Vy,Vz;
  internal SpringTip(string bone,float dt,float length,float tx,float ty,float tz,float x,float y,float z,float vx,float vy,float vz){
   Bone=bone;Seconds=dt;Length=length;TargetX=tx;TargetY=ty;TargetZ=tz;
   X=x;Y=y;Z=z;Vx=vx;Vy=vy;Vz=vz;
  }
 }
 public static partial class Foundation {
  static readonly Channel<SpringTip> Springs=new Channel<SpringTip>(v=>v.Length>0&&v.Length<100&&
   v.X*v.X+v.Y*v.Y+v.Z*v.Z<=16*v.Length*v.Length&&v.Vx*v.Vx+v.Vy*v.Vy+v.Vz*v.Vz<=40000);
  public static IDisposable OnSpring(string id,Adjust<SpringTip> callback)=>Springs.Add(id,callback);
  internal static bool HasSpring(string id)=>Springs.Has(id);
  internal static bool SolveSpring(Actor actor,ref SpringTip tip)=>Springs.Apply(actor,ref tip);
  static readonly Channel<Dynamics> Physics=new Channel<Dynamics>(v=>In(v.Hair,4)&&In(v.Cloth,4)&&In(v.Accessories,4)&&
   v.FrequencyScale>=.25f&&v.FrequencyScale<=2&&v.DampingScale>=.25f&&v.DampingScale<=2);
  public static IDisposable OnPhysics(string id,Adjust<Dynamics> callback)=>Physics.Add(id,callback);
  internal static bool Simulate(Actor actor,ref Dynamics state)=>Physics.Apply(actor,ref state);
  internal static bool HasPhysics(string id)=>Physics.Has(id);
 }
}
