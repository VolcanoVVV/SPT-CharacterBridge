using System.Collections.Generic;
using CharacterBridge;
using UnityEngine;
#if CB_CLIENT
using BepInEx;
#endif
namespace LocalRoles {
#if CB_CLIENT
 [BepInPlugin("local.characterbridge.lacrimosa","安魂曲 · 鎏金交响诗","0.1.7")]
 [BepInDependency("com.volcano.characterbridge","0.9.0")]
 [BepInProcess("EscapeFromTarkov.exe")]
 public sealed class LacrimosaEntry:BepInEx.Unity.IL2CPP.BasePlugin {
  readonly LacrimosaFit provider=new LacrimosaFit();
  public override void Load()=>RoleModule.Register("Lacrimosa",provider);
  public override bool Unload(){RoleModule.Unregister("Lacrimosa",provider);return true;}
 }
#endif
 public sealed class LacrimosaFit:RoleModule {
  float amount=1;
  public override string LocalParameters=>@"{""version"":1,""controls"":[{""id"":""cuffSpace"",""group"":""衣装"",""name"":""垂手避让裙摆"",""description"":""双臂自然下垂时给宽袖留出空间，0 关闭，1 使用推荐值。"",""min"":0,""max"":1.12,""value"":1}]}";
  public override void SetParameter(string key,float value){if(key=="cuffSpace")amount=Mathf.Clamp(value,0,1.12f);}
  public override void Tune(MotionNode node,JointSettings joint){
   if(node.bone=="Bn_m_callor_001")joint.Tune(4.6f,.72f,7f,.38f);
  }
  public override RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> map){
   if(rig.P.art?.role?.controls==null||!System.Array.Exists(rig.P.art.role.controls,c=>c.id=="silk")||
     !map.ContainsKey("pelvis")||!map.ContainsKey("upperarm_l")||!map.ContainsKey("upperarm_r")||
     !map.ContainsKey("hand_l")||!map.ContainsKey("hand_r"))return null;
   return new Sleeves(this,rig,map);
  }
  // Use the display skeleton only. Preserve bone lengths and finger rotations.
  sealed class Sleeves:RoleMotion {
   readonly LacrimosaFit settings;
   readonly JacketMotion jacket;

   readonly Rig rig;
   readonly Transform pelvis;
   readonly Transform[] arms,hands;
   readonly Quaternion[] local=new Quaternion[2],applied=new Quaternion[2];
   readonly Transform ribbon,end;
   Quaternion ribbonPose,ribbonApplied;
   float guard;
   bool changed;
   public Sleeves(LacrimosaFit fit,Rig rig,Dictionary<string,Transform> map){
    map.TryGetValue("Bn_r_clothD_001",out ribbon);
    map.TryGetValue("Bn_r_clothD_003",out end);
    settings=fit;jacket=new JacketMotion(rig,map);this.rig=rig;pelvis=map["pelvis"];
    arms=new[]{map["upperarm_l"],map["upperarm_r"]};
    hands=new[]{map["hand_l"],map["hand_r"]};
   }
   public override void BeforePose(){jacket.Clear();RestoreArms();}
   public override void Restore(){jacket.Clear();RestoreArms();}
   void RestoreArms(){
    if(!changed)return;
    if(guard>0&&ribbon&&Quaternion.Angle(ribbon.localRotation,ribbonApplied)<.1f)ribbon.localRotation=ribbonPose;
    guard=0;
    for(int j=0;j<2;j++)if(arms[j]&&Quaternion.Angle(arms[j].localRotation,applied[j])<.1f)arms[j].localRotation=local[j];
    changed=false;
   }
   static float Ramp(float lo,float hi,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(lo,hi,x));
   public override void BeforeSprings(float dt,float strength,bool reset){
    jacket.Clear();RestoreArms();
    CorrectArms();
    jacket.Fit(dt,reset,DanceWeight);
   }
   void CorrectArms(){
    if(settings.amount==0||DanceWeight>=.999f||rig.ItemScale!=1||!pelvis)return;
    var up=((arms[0].position+arms[1].position)*.5f-pelvis.position).normalized;
    var axis=Vector3.ProjectOnPlane(arms[1].position-arms[0].position,up).normalized;
    float both=1-Mathf.Clamp01(DanceWeight);
    for(int j=0;j<2;j++){
     Vector3 d=hands[j].position-arms[j].position;
     float side=Vector3.Dot(d,axis)*(j==0?-1:1);
     both*=Ramp(.69f,.82f,-Vector3.Dot(d.normalized,up))*Ramp(-.024f,.026f,side);
    }
    if(both<.001f)return;
    for(int j=0;j<2;j++){
     var arm=arms[j];var outward=j==0?-axis:axis;
     var d=hands[j].position-arm.position;
     var along=Vector3.ProjectOnPlane(d,outward);
     float lateral=Vector3.Dot(d,outward);
     float desired=Mathf.Min(.68f*d.magnitude,.248f*settings.amount);
     float correction=Mathf.Max(0,desired-lateral)*both;
     float side=lateral+correction;
     local[j]=arm.localRotation;
     if(correction>.0001f){
      var target=along.normalized*Mathf.Sqrt(Mathf.Max(0,d.sqrMagnitude-side*side))+outward*side;
      arm.rotation=Quaternion.FromToRotation(d,target)*arm.rotation;
     }
     applied[j]=arm.localRotation;
    }
    changed=true;guard=both*Mathf.Clamp01(settings.amount);
   }
   public override void AfterSprings(bool active){
    jacket.Commit();
    if(jacket.Enabled)return;
    if(!changed||!ribbon||!end||guard<=0)return;
    // Guide the long front trim around the flared waist, retaining the simulated bend.
    Vector3 up=((arms[0].position+arms[1].position)*.5f-pelvis.position).normalized;
    Vector3 side=Vector3.ProjectOnPlane(arms[1].position-arms[0].position,up).normalized;
    Vector3 forward=Vector3.Cross(side,up);
    Vector3 from=end.position-ribbon.position;
    float front=Vector3.Dot(end.position-pelvis.position,forward);
    var push=Mathf.Clamp(.18f-front,0,.18f);
    var target=from+forward*push+side*(push*.33f);
    ribbonPose=ribbon.localRotation;
    ribbon.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(from,target),guard)*ribbon.rotation;
    ribbonApplied=ribbon.localRotation;
   }
  }
 }
}
