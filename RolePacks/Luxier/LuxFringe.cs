using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Authored for Luxier's 90,394-vertex PMX. Coordinates are in bind metres.
// Only rotate the existing chains after their springs. Both coincident
// layers of the fringe therefore keep exactly the same skinned surface.
internal sealed class LuxFringe {
 struct Link {
  public Transform joint;
  public Vector3 bind,tip,free;
  public Quaternion saved;
 }
 readonly Transform head,chest;
 readonly Transform[] shoulders,elbows;
 readonly Matrix4x4 headBind,chestBind;
 readonly Link[] fringe,locks;
 bool applied;
 public static bool Supports(Dictionary<string,Transform> map){
  foreach(string key in new[]{"head","spine_05","upperarm_l","upperarm_r","lowerarm_l","lowerarm_r"})
   if(!map.ContainsKey(key))return false;
  for(int i=168;i<=212;i++)if(!map.TryGetValue("pmx_b"+i,out var joint)||!joint.parent)return false;
  return true;
 }
 public LuxFringe(SkinnedMeshRenderer skin,Dictionary<string,Transform> map){
  head=map["head"];chest=map["spine_05"];
  shoulders=new[]{map["upperarm_r"],map["upperarm_l"]};
  elbows=new[]{map["lowerarm_r"],map["lowerarm_l"]};
  var bones=skin.bones;var bind=skin.sharedMesh.bindposes;
  Matrix4x4 Bind(Transform t)=>bind[System.Array.IndexOf(bones,t)];
  headBind=Bind(head);chestBind=Bind(chest);
  Link Make(int id){
   var t=map["pmx_b"+id];var m=Bind(t);
   var a=m.inverse.MultiplyPoint3x4(Vector3.zero);
   var d=a-Bind(t.parent).inverse.MultiplyPoint3x4(Vector3.zero);
   if(map.TryGetValue("pmx_b"+(id+1),out var next)&&next.parent==t)
    d=Bind(next).inverse.MultiplyPoint3x4(Vector3.zero)-a;
   return new Link{joint=t,bind=a+d,tip=m.MultiplyVector(d)};
  }
  int[] ids={168,169,172,174,175,177,178,179,180,181,182,187,188,189,190,191,192};
  fringe=System.Array.ConvertAll(ids,Make);
  locks=new Link[16];
  for(int i=0;i<locks.Length;i++)locks[i]=Make(197+i);
 }
 public void Clear(){
  if(!applied)return;
  for(int i=0;i<fringe.Length;i++)if(fringe[i].joint)fringe[i].joint.localRotation=fringe[i].saved;
  for(int i=0;i<locks.Length;i++)if(locks[i].joint)locks[i].joint.localRotation=locks[i].saved;
  applied=false;
 }
 static void Aim(Transform t,Vector3 a,Vector3 b){
  if((b-a).sqrMagnitude<1e-12f||b.sqrMagnitude<1e-10f)return;
  t.rotation=MotionSpace.Swing(a,b)*t.rotation;
 }
 public void Solve(){
  if(applied||!head||!chest)return;
  applied=true;
  // Both constraints share the chest pivot, including shoulder inputs.
  // Dropping the world translation after multiplication would lose precision.
  var neck=MotionSpace.Offset(chest,head);
  var skull=head.localToWorldMatrix;
  skull.SetColumn(3,new Vector4(neck.x,neck.y,neck.z,1));
  skull*=headBind;var local=skull.inverse;
  for(int i=0;i<fringe.Length;i++){
   ref var link=ref fringe[i];var t=link.joint;
   link.saved=t.localRotation;
   var pivot=neck+MotionSpace.Offset(head,t);
   var end=t.TransformVector(link.tip);var p=local.MultiplyPoint3x4(pivot+end);
   // Behind the eye corners the surface turns sharply into the temples.
   // Preserve outward and tangential movement on the free side of the face.
   var rest=link.bind;float sign=Mathf.Sign(rest.x);
   if(Mathf.Abs(rest.x)>.027f)p.x=sign*Mathf.Max(sign*p.x,Mathf.Abs(rest.x));
   p.z=Mathf.Max(p.z,rest.z);
   Aim(t,end,skull.MultiplyPoint3x4(p)-pivot);
  }
  var torso=chest.localToWorldMatrix;
  torso.SetColumn(3,new Vector4(0,0,0,1));
  torso*=chestBind;var body=torso.inverse;
  for(int i=0;i<locks.Length;i++){
   ref var link=ref locks[i];var t=link.joint;
   link.saved=t.localRotation;
   link.free=body.MultiplyVector(t.TransformVector(link.tip));
  }
  float lift=0,raise=0,high=0,overhead=0;
  for(int i=0;i<locks.Length;i++){
   ref var link=ref locks[i];var t=link.joint;
   int k=i%8;
   if(k==0){
    int sideIndex=i/8;
    var arm=body.MultiplyVector(MotionSpace.Offset(shoulders[sideIndex],elbows[sideIndex])).normalized;
    lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.78f,.06f,arm.y+.36f*arm.z));
    var shoulder=body.MultiplyPoint3x4(MotionSpace.Offset(chest,shoulders[sideIndex]));
    // The sleeve top follows the clavicle, independently of elbow angle.
    float height=shoulder.y-1.21f,advance=shoulder.z+.056f;
    raise=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.003f,.046f,Mathf.Max(height,height+.77f*advance)));
    high=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.025f,.073f,height+.36f*advance));
    overhead=high*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.73f,arm.y))
     *Mathf.SmoothStep(0,1,Mathf.InverseLerp(.012f,.05f,advance));
    if(raise<=0)continue;
   }
   float sign=i<8?1:-1;
   var end=t.TransformVector(link.tip);var pivot=body.MultiplyPoint3x4(neck+MotionSpace.Offset(head,t));
   // Keep the free spring direction, with a vertical bias below the ear.
   // Sampling before correction avoids turning a deflected tip back up.
   float follow=Mathf.SmoothStep(0,1,k*.25f);
   var natural=k==0?locks[i+1].bind-link.bind:link.bind-locks[i-1].bind;
   var dir=Vector3.Lerp(link.free,natural,follow*.58f);
   var q=pivot+dir;
   var inHead=local.MultiplyPoint3x4(torso.MultiplyPoint3x4(q));
   float jaw=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.28f,1.345f,inHead.y));
   inHead.x=sign*Mathf.Max(sign*inHead.x,.066f*jaw);
   q=body.MultiplyPoint3x4(skull.MultiplyPoint3x4(inHead));
   // Raised sleeves approach from the outside. Route the ends through
   // the open space in front of the scarf, leaving resting arms alone.
   float sleeve=Mathf.Max(lift*Mathf.SmoothStep(0,1,(1.345f-q.y)/.105f),raise*Mathf.SmoothStep(0,1,(1.37f+.022f*high-q.y)/.068f));
   q.x=sign*Mathf.Lerp(sign*q.x,Mathf.Min(sign*q.x,.058f),sleeve*(.52f+.48f*lift));
   // Slide diagonally around the folded edge, away from the chin.
   float down=Mathf.Clamp01((1.316f-q.y)/.112f);
   float edge=-.034f+.088f*down+.014f*Mathf.SmoothStep(0,1,(down-.63f)/.37f);
   float shoulderEdge=.055f+.023f*high-.40f*(q.y-1.26f);
   edge=Mathf.Lerp(edge,Mathf.Max(edge,shoulderEdge),raise*Mathf.SmoothStep(0,1,(1.397f+.023f*high-q.y)/.066f));
   edge+=.028f*Mathf.SmoothStep(0,1,(1.212f-q.y)/.039f);
   float side=sign*q.x;
   float push=Mathf.Max(0,edge+.011f*sleeve-q.z-.8f*Mathf.Min(.031f,side-.058f));
   q.x+=sign*push*.48f*(1-sleeve);q.z+=push*(.64f+.36f*sleeve);
   q.x=sign*Mathf.Max(sign*q.x,.051f*follow);
   var goal=q-pivot;
   // Above the head, cover the upper sleeve rim before dropping the tip.
   float rim=.94f*overhead*Mathf.SmoothStep(0,1,(5-k)*.5f);
   goal.y=Mathf.Min(-.014f,goal.y)*(1-.78f*rim);
   goal.z+=.025f*rim;
   goal=MotionSpace.Bend(natural,goal,.83f+.17f*raise+.125f*high+.49f*rim);
   if(k==0)goal=Vector3.Lerp(link.free,goal,(.72f+.25f*high)*raise);
   Aim(t,end,torso.MultiplyVector(goal));
  }
 }
}
}
