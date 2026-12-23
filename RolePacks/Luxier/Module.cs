using System;
using System.Collections.Generic;
using UnityEngine;
#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
 [BepInPlugin("local.characterbridge.luxier","Luxier / CharacterBridge","1.2.1")]
 [BepInDependency("com.volcano.characterbridge","0.9.0")]
 [BepInProcess("EscapeFromTarkov.exe")]
 public sealed class LuxierEntry:BepInEx.Unity.IL2CPP.BasePlugin {
  readonly CharacterBridge.LuxierModule module=new CharacterBridge.LuxierModule();
  public override void Load()=>CharacterBridge.RoleModule.Register("Luxier",module);
  public override bool Unload(){CharacterBridge.RoleModule.Unregister("Luxier",module);return true;}
 }
}
#endif

namespace CharacterBridge {
public sealed class LuxierModule:RoleModule {
 internal float bounce=1,clearance=1;
 public override string LocalParameters=>@"{""version"":1,""controls"":[
 {""id"":""beltSwing"",""group"":""腰挂"",""name"":""链饰摆幅"",""description"":""控制河豚与链坠的惯性摆动，零保留避让。"",""min"":0,""max"":1.6,""value"":1,""percent"":true},
 {""id"":""beltGap"",""group"":""腰挂"",""name"":""腰挂碰撞补偿"",""description"":""调节抬腿和弯腰时挂饰沿短裤外侧的避让量。"",""min"":0,""max"":1.3,""value"":1,""percent"":true}]}";
 public override void SetParameter(string key,float value){
  if(float.IsNaN(value)||float.IsInfinity(value))return;
  if(key=="beltSwing")bounce=Mathf.Clamp(value,0,1.6f);
  if(key=="beltGap")clearance=Mathf.Clamp(value,0,1.3f);
 }
 public override RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> map){
  if(rig.Skin.sharedMesh.vertexCount!=90394||!map.ContainsKey("pmx_b290")||!LuxFringe.Supports(map))return null;
  return new LuxMotion(this,rig,map);
 }
 public override void Tune(MotionNode row,JointSettings j){
  if(!row.bone.StartsWith("pmx_b",StringComparison.Ordinal)||!int.TryParse(row.bone.Substring(5),out int id))return;
  if(id>=168&&id<=196&&row.group=="Hair"){
   // All of these chains share the bangs mesh. Bound total rotation
   // relative to the skull so the ends cannot inherit four full swings.
   bool temple=(id>=179&&id<=182)||(id>=187&&id<=192);
   bool outer=(id>=183&&id<=186)||id>=193;
   j.limitChain=true;j.cone=outer?7:temple?3.2f:4;
   j.Tune(outer?4.7f:6.2f,.86f,outer?5:2.8f,outer?.23f:.14f);
  }else if(id>=197&&id<=212&&row.group=="Side"){
   float u=((id-197)%8)/7f;
   j.limitChain=true;j.cone=3+9*u;
   j.Tune(5.6f-1.1f*u,.84f,3+3*u,.17f+.09f*u);
  }else if(id>=248&&id<=289){
   j.limitChain=true;j.cone=14;j.Tune(5.9f,.83f,7.5f,.32f);
  }else if(id==290){j.limitChain=true;j.cone=17;j.Tune(4.3f,.81f,16,.38f);}
 }
}
internal sealed class LuxMotion:RoleMotion,IArmClearance {
 readonly LuxBelt belt;
 readonly LuxFringe fringe;
 readonly LuxierModule owner;
 public float Clearance=>owner.clearance;
 public void Frame(Matrix4x4 to)=>belt.Frame(to);
 public void Guard(Vector3 point,float radius,ref Vector3 correction)=>belt.Guard(point,radius,ref correction);
 public LuxMotion(LuxierModule settings,Rig rig,Dictionary<string,Transform> map){
  belt=new LuxBelt(settings,rig.Skin,map);owner=settings;
  fringe=new LuxFringe(rig.Skin,map);
 }
 float step;bool reset;
 public override void BeforePose(){belt.Clear();fringe.Clear();}
 public override void BeforeSprings(float dt,float strength,bool jump){step=dt;reset=jump;}
 public override void AfterSprings(bool active){
  fringe.Solve();
  if(!active&&reset){belt.Reset();return;}
  belt.Solve(step,reset);
 }
 public override void Restore(){belt.Reset();fringe.Clear();}
}
}
