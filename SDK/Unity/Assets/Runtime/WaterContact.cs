using System;
using System.Linq;
using UnityEngine;

namespace com.volcano.characterbridge {
// The live plane is in world space. The drying marks stay in the mesh's bind space.
public struct WetFoot {
 public const float Dry=-10000;
 public float plane,high,amount,low,lowerAmount;
 public Vector4 Marks=>new Vector4(high,amount,low,lowerAmount);
 public void Step(float water,float height,float fade){
  plane=water;
  amount=Mathf.Max(0,amount-fade);
  lowerAmount=Mathf.Max(0,lowerAmount-fade);
  if(amount==0 && lowerAmount>0){high=low;amount=lowerAmount;lowerAmount=0;}
  if(water==Dry)return;
  if(amount==0 || height>=high-.012f){
   high=height;amount=1;lowerAmount=0;
  }else{
   low=height;lowerAmount=1;
  }
 }
}

public sealed class WaterContact {
 public delegate float Sample(Vector3 sole);
 public WetFoot left,right;
 readonly Leg a,b;
 readonly float scale;
 public bool Ready=>a!=null&&b!=null;
 internal Vector3 LeftSole=>a.Sole(scale);
 internal Vector3 RightSole=>b.Sole(scale);
 sealed class Leg {
  public Transform ankle,knee,hip;
  public float heel,shin,thigh;
  public Vector3 toe;
  public Vector3 Sole(float scale)=>ankle.position-Vector3.up*(heel*scale);
  public float Height(float y,float scale){
   float h=ankle.position.y,k=knee.position.y,t=hip.position.y;
   if(y<=h)return heel+(y-h)/scale;
   if(y<k)return heel+shin*Mathf.InverseLerp(h,k,y);
   if(y<t)return heel+shin+thigh*Mathf.InverseLerp(k,t,y);
   return heel+shin+thigh+(y-t)/scale;
  }
 }
 // Pick the two lowest IK endpoints, ordered by bind X. No actor or bone names are assumed.
 public WaterContact(SkinnedMeshRenderer skin,Profile p){
  scale=skin.transform.lossyScale.y;
  var bones=skin.bones;var bind=skin.sharedMesh.bindposes;
  var min=skin.sharedMesh.bounds.min.y;
  int Index(string name)=>Array.FindIndex(bones,x=>x&&x.name==name);
  Vector3 Point(int i)=>bind[i].inverse.GetColumn(3);
  var legs=p.chains.Select(c=>new{foot=Index(c.end),knee=Index(c.mid),hip=Index(c.start)})
   .Where(c=>c.foot>=0&&c.knee>=0&&c.hip>=0&&Point(c.foot).y-min<skin.sharedMesh.bounds.size.y*.25f)
   .OrderBy(c=>Point(c.foot).y).Take(2).OrderBy(c=>Point(c.foot).x)
   .Select(c=>new Leg{ankle=bones[c.foot],knee=bones[c.knee],hip=bones[c.hip],
    toe=bind[c.foot].MultiplyVector(Vector3.forward*.11f),
    heel=Point(c.foot).y-min,shin=Point(c.knee).y-Point(c.foot).y,thigh=Point(c.hip).y-Point(c.knee).y}).ToArray();
  if(legs.Length==2){a=legs[0];b=legs[1];}
  Clear();
 }
 public void Clear(){left=right=new WetFoot{plane=WetFoot.Dry};}
 public void Update(Sample sample,float fade){
  if(!Ready)return;
  Step(ref left,a,sample,fade);Step(ref right,b,sample,fade);
 }
 void Step(ref WetFoot foot,Leg leg,Sample sample,float fade){
  var sole=leg.Sole(scale);
  float y=sample(sole);
  // Catch toe-only steps before the ankle crosses the shore.
  if(y==WetFoot.Dry)y=sample(sole+Vector3.ProjectOnPlane(leg.ankle.rotation*leg.toe,Vector3.up)*scale);
  if(y<sole.y-.015f)y=WetFoot.Dry;
  foot.Step(y,y==WetFoot.Dry?0:leg.Height(y,scale),fade);
 }
}

// Physics sampler shared by SDK fixtures and the client. Includes trigger volumes.
public static class WaterProbe {
 public static float Plane(Vector3 sole,int mask){
  if(mask!=0 && Physics.Raycast(sole+Vector3.up*2.15f,Vector3.down,out var hit,2.17f,mask,QueryTriggerInteraction.Collide))
   return hit.point.y;
  if(mask!=0 && Physics.SphereCast(sole+Vector3.up*2.15f,.04f,Vector3.down,out hit,2.17f,mask,QueryTriggerInteraction.Collide))
   return hit.point.y;
  return WetFoot.Dry;
 }
}
}
