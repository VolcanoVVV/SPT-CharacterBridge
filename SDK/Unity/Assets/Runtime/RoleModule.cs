using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
public static partial class ArmSize {
 static partial void AdjustFit(Profile p,Dictionary<string,Vector3> model,Dictionary<string,Vector3> host,
   Dictionary<string,string> names,ref float ratio){
  var extension=RoleModule.Find(p.id);
  if(extension!=null)ratio=extension.FitScale(p,model,host,names,ratio);
 }
}
// Trusted local plugins register at startup. No assembly, path or type is read from a model.
public abstract class RoleModule {
 static readonly Dictionary<string,RoleModule> installed=new Dictionary<string,RoleModule>(StringComparer.OrdinalIgnoreCase);
 public static void Register(string id,RoleModule provider){
  if(string.IsNullOrWhiteSpace(id)||provider==null)throw new ArgumentException("Missing local provider");
  installed.Add(id,provider);
 }
 public static void Unregister(string id,RoleModule provider){
  if(Find(id)==provider)installed.Remove(id);
 }
 public static RoleModule Find(string id)=>id!=null&&installed.TryGetValue(id,out var m)?m:null;
 public virtual void Configure(Profile p){}
 // Only an installed local extension can opt in. No callback or path comes from a server bundle.
 public virtual string LocalParameters=>null;
 public virtual void SetParameter(string key,float value){}
 // A non-null mesh must be a new instance owned by the pack.
 public virtual Mesh PrepareMesh(Mesh source)=>null;
 // A role can own the display mesh for one host renderer. Null keeps the stock path.
 public virtual FirstPersonPose CreateFirstPerson(Profile profile,SkinnedMeshRenderer avatar,SkinnedMeshRenderer host)=>null;
 public virtual RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> bones)=>null;
 public virtual float MotionGain(MotionNode node)=>1;
 public virtual void Tune(MotionNode node,JointSettings joint){}
 public virtual float FitScale(Profile p,Dictionary<string,Vector3> model,Dictionary<string,Vector3> host,
   Dictionary<string,string> drivers,float standard)=>standard;
}
public abstract class RoleMotion {
 public MotionContacts Contacts {get;protected set;}
 public float DanceWeight;
 // Optional model-local wind. A zero response leaves existing roles untouched.
 public virtual Vector3 Airflow(float delay)=>Vector3.zero;
 public virtual void BeforePose(){}
 public virtual void Restore(){}
 public virtual void BeforeSprings(float dt,float strength,bool reset){}
 public virtual void AfterSprings(bool active){}
}
public sealed class JointSettings {
 public float windDegrees,windDelay;
 public bool limitChain,custom;
 public float cone,gravity,frequency,damping,degrees,inertia;
 public void Tune(float f,float d,float angle,float coupling){
  custom=true;frequency=f;damping=d;degrees=angle;inertia=coupling;
 }
}
}
