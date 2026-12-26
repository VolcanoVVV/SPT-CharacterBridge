using System;
using System.Collections.Generic;
using UnityEngine;
using M=CharacterBridge.MotionMath;

namespace CharacterBridge {
// PMX chain 377..390. Resist radial stretch and let the heavier end swing
// under effective gravity. Body contact is expressed about the clasp, so the
// chain cannot choose the inside of a fold merely because it is closer.
internal sealed class DaniyaPendant {
 readonly Transform[] links=new Transform[14];
 readonly Quaternion[] rest=new Quaternion[14];
 readonly Transform[] bones;
 readonly Matrix4x4[] bind,animated;
 readonly Quaternion parentAxis;
 readonly float scale;
 readonly int[] used;
 readonly Sample[] cover;
 readonly int baseCount;
 struct Sample {
  public Vector3 pos;
  int a,b,c,d;
  float wa,wb,wc,wd;

  public Sample(Vector3 vertex,BoneWeight w){
   pos=vertex;
   a=w.boneIndex0;b=w.boneIndex1;c=w.boneIndex2;d=w.boneIndex3;
   wa=w.weight0;wb=w.weight1;wc=w.weight2;wd=w.weight3;
  }

  public Vector3 Read(Matrix4x4[] m){
   var result=M.Mul(M.Point(m[a],pos),wa);
   if(wb>0)result=M.Add(result,M.Mul(M.Point(m[b],pos),wb));
   if(wc>0)result=M.Add(result,M.Mul(M.Point(m[c],pos),wc));
   if(wd>0)result=M.Add(result,M.Mul(M.Point(m[d],pos),wd));
   return result;
  }
 }
 Vector3 last,velocity,acceleration;
 // Mass values are art-direction defaults, not measurements of the source.
 public static float GemGrams=14f,LinkGrams=.22f,Flex=.84f,Drag=.77f,Swing=1;
 const int Cord=11;
 // Local, pivot-relative point masses. The terminal point carries the entire gem.
 readonly Vector3[] point=new Vector3[Cord+1],speedAt=new Vector3[Cord+1],prior=new Vector3[Cord+1];
 readonly float[] length=new float[Cord];
 readonly Vector2[] curve=new Vector2[Cord];
 Quaternion previousFrame;
 Vector2 gem,gemRate;
 float yawRate,pitchRate,roll,pitch;
 public float Roll=>roll;
 public float Pitch=>pitch;
 // Permit a folded panel to lift the gem above its pivot. This is a
 // collision-only allowance; unconstrained swing remains below the clasp.
 const float RaisedLimit=2.46f;
 readonly float[] inner=new float[48];
 public DaniyaPendant(Rig rig,Dictionary<string,Transform> map){
  var mesh=rig.Skin.sharedMesh;scale=rig.P.scale;
  bones=rig.Skin.bones;bind=mesh.bindposes;animated=new Matrix4x4[bind.Length];
  for(int i=0;i<links.Length;i++){
   links[i]=map["aux_"+(377+i)];
   rest[i]=bind[Array.IndexOf(bones,links[i])].inverse.rotation;
  }
  for(int k=0;k<Cord;k++){
   var a=bind[Array.IndexOf(bones,links[k])].inverse.GetColumn(3);
   var b=bind[Array.IndexOf(bones,links[k+1])].inverse.GetColumn(3);
   length[k]=Vector3.Distance(a,b);
   if(length[k]<.0001f||links[k+1].parent!=links[k])throw new ArgumentException("Pendant bind chain");
  }
  parentAxis=bind[Array.IndexOf(bones,links[0].parent)].rotation;
  Vector3 pivot=bind[Array.IndexOf(bones,links[0])].inverse.GetColumn(3);
  var vertices=mesh.vertices;var weights=mesh.boneWeights;
  var cloth=new HashSet<int>(mesh.GetTriangles(14));
  cloth.UnionWith(mesh.GetTriangles(15));
  var selected=new List<Sample>();var folds=new List<Sample>();var indices=new HashSet<int>();
  foreach(int k in cloth){
   var p=vertices[k];
   if(p.y<.72f||p.y>1.164f||p.z<.014f||Mathf.Abs(p.x)>.19f)continue;
   var w=weights[k];
   (p.y<.862f||Mathf.Abs(p.x)>.154f?folds:selected).Add(new Sample(p,w));
   indices.Add(w.boneIndex0);
   if(w.weight1>0)indices.Add(w.boneIndex1);
   if(w.weight2>0)indices.Add(w.boneIndex2);
   if(w.weight3>0)indices.Add(w.boneIndex3);
  }
  baseCount=selected.Count;selected.AddRange(folds);
  used=new int[indices.Count];indices.CopyTo(used);cover=selected.ToArray();
  // Measure the inside edge of the actual metal, including the full gem below
  // the final weighted link. Store one conservative angular bound per 5 mm.
  var metal=new HashSet<int>(mesh.GetTriangles(17));
  for(int k=0;k<inner.Length;k++){
   float r=(k+.5f)*.005f;float minimum=10;
   foreach(int index in metal){
    var p=vertices[index]-pivot;
    if(p.y>=0||Mathf.Abs(Mathf.Sqrt(p.y*p.y+p.z*p.z)-r)>.013f)continue;
    minimum=Mathf.Min(minimum,Mathf.Atan2(p.z,-p.y));
   }
   inner[k]=minimum>2?Mathf.Lerp(-.03f,.19f,r/.227f):minimum;
  }
 }
 float Outside(Quaternion rotation,Vector3 pivot){
  var frame=Matrix4x4.TRS(pivot,rotation,Vector3.one*scale).inverse;
  foreach(int i in used)animated[i]=frame*bones[i].localToWorldMatrix*bind[i];
  float angle=-.052f;
  // A high knee can fold the lower front back toward the clasp. Include
  // the next rows only when the upper panel actually starts to lift.
  for(int i=0;i<cover.Length;i++){
   if(i==baseCount&&angle<.28f)break;
   var p=cover[i].Read(animated);
   if((p.y>-.030f&&p.z<.052f)||p.y>.13f||p.y<-.246f||p.z<-.032f||Math.Abs(p.x)>.06f)continue;
   float r2=p.y*p.y+p.z*p.z;
   if(r2>.249f*.249f)continue;
   float r=MathF.Sqrt(r2);
   float halfWidth=r>.162f?.035f:.020f;
   float side=Math.Max(0,Math.Abs(p.x)-halfWidth);
   if(side>.015f)continue;
   int k=Math.Min(inner.Length-1,(int)(r*200));
   // Above a seated thigh the clearance has to act along the local
   // normal. Forward-only padding vanishes as the metal tips horizontal.
   float required=MathF.Atan2(p.z+.008f,-p.y)-inner[k];
   required+=.062f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.17f,.81f,required));
   float w=1-Mathf.SmoothStep(0,1,side/.015f);
   angle=Math.Max(angle,Mathf.Lerp(-.052f,required,w));
  }
  return Math.Min(angle,RaisedLimit);
 }
 // Enforce link lengths in both directions. Apply only the curvature left
 // after removing the bulk swing, which has its own dress contact constraint.
 void Bend(Quaternion frame,Vector3 force,float mass,float strand,float drag,float softness,int steps,float h,bool snap){
  if(snap){
   Array.Clear(speedAt,0,speedAt.Length);
   for(int j=1;j<=Cord;j++)point[j]=point[j-1]+Vector3.down*length[j-1];
  }else{
   var change=Quaternion.Inverse(frame)*previousFrame;
   for(int j=1;j<=Cord;j++){
    point[j]=M.Rotate(change,point[j]);
    speedAt[j]=M.Rotate(change,speedAt[j]);
   }
  }
  previousFrame=frame;
  float tipWeight=strand/(strand+mass);
  void Constrain(int j){
   var d=M.Sub(point[j],point[j-1]);
   // Match Vector3.magnitude's single conversion after the full sum.
   float size=(float)Math.Sqrt(d.x*d.x+d.y*d.y+d.z*d.z);
   if(size<1e-7f)return;
   Vector3 error=M.Mul(d,1-length[j-1]/size);
   float fraction=j==1?1:j==Cord?tipWeight:.5f;
   point[j]=M.Sub(point[j],M.Mul(error,fraction));
   if(j>1)point[j-1]=M.Add(point[j-1],M.Mul(error,1-fraction));
  }
  float decay=Mathf.Exp(-h*drag*4.5f);
  for(int step=0;step<steps&&h>.000001f;step++){
   for(int j=1;j<=Cord;j++){
    prior[j]=point[j];
    point[j]=M.Add(point[j],M.Mul(M.Add(M.Mul(speedAt[j],decay),M.Mul(force,h)),h));
   }
   // A direct anchor-to-weight constraint prevents solver stretch at extreme mass ratios.
   for(int iteration=0;iteration<8;iteration++){
    float reach=0;
    for(int j=1;j<=Cord;j++){
     reach+=length[j-1];
     point[j]=M.Limit(point[j],reach);
     Constrain(j);
    }
    for(int j=Cord;j>=1;j--)Constrain(j);
   }
   for(int j=1;j<=Cord;j++)speedAt[j]=M.Limit(M.Divide(M.Sub(point[j],prior[j]),h),2.2f);
  }
  var chord=point[Cord].normalized;
  // Project deviations onto an orthogonal frame rather than subtracting
  // polar angles, which wrap when a lifted panel tips the chain horizontal.
  var right=Vector3.Cross(Vector3.forward,chord);
  if(right.sqrMagnitude<.04f)right=Vector3.right;
  right.Normalize();
  var front=Vector3.Cross(chord,right).normalized;
  for(int j=0;j<Cord;j++){
   var d=(point[j+1]-point[j]).normalized;
   var aim=new Vector2(Vector3.Dot(d,right),Vector3.Dot(d,front));
   var limit=Vector2.ClampMagnitude(aim,.43f)*softness;
   curve[j]=snap?Vector2.zero:Vector2.Lerp(curve[j],limit,1-Mathf.Exp(-h*steps*32));
  }
 }
 public void Step(float dt,bool reset,MotionContacts.Quality level,Vector3 wind){
  var pivot=links[0].position;
  var torso=links[0].parent.rotation*parentAxis;
  var inv=Quaternion.Inverse(torso);
  var delta=pivot-last;
  reset|=dt<=0||dt>.125f||delta.sqrMagnitude>.16f||Quaternion.Angle(previousFrame,torso)>75;
  last=pivot;
  var speed=reset?Vector3.zero:Vector3.ClampMagnitude(delta/dt,6);
  var force=reset?Vector3.zero:Vector3.ClampMagnitude((speed-velocity)/dt,13);
  acceleration=reset?Vector3.zero:Vector3.Lerp(acceleration,force,1-Mathf.Exp(-dt*10));
  velocity=speed;
  float mass=Mathf.Clamp(GemGrams,3,80);
  float strand=Mathf.Clamp(LinkGrams,.05f,1.5f);
  float softness=Mathf.Clamp01(Flex);
  float drag=Mathf.Clamp(Drag,.1f,2.5f);
  float gain=Mathf.Clamp(Swing,0,2);
  float load=mass/(mass+strand*Cord);
  var gravity=inv*(Physics.gravity+gain*(-(.44f+.22f*load)*acceleration+wind*(.53f-.38f*load)));
  float targetRoll=Mathf.Clamp(Mathf.Atan2(gravity.x,Mathf.Max(3,-gravity.y)),-.41f,.41f);
  float targetPitch=Mathf.Clamp(Mathf.Atan2(gravity.z,Mathf.Max(3,-gravity.y))-.13f,-.28f,1.19f);
  if(reset){roll=targetRoll;pitch=targetPitch;pitchRate=yawRate=0;}
  int steps=Mathf.Clamp(Mathf.CeilToInt(dt*120-.0001f),1,12);
  float h=Mathf.Clamp(dt,0,.10f)/steps;
  var gemTarget=new Vector2(targetRoll,targetPitch);
  if(reset){
   gem=gemTarget;gemRate=Vector2.zero;
   previousFrame=torso;
  }
  for(int i=0;i<steps;i++){
   // The heavy end lags an abrupt change in direction, then pulls the
   // adjoining rings. Integrate velocities before applying any new angle.
   float spring=3800f/(mass+6);
   gemRate+=h*(spring*(gemTarget-gem)-((.6f+.3f*drag)*Mathf.Sqrt(spring))*gemRate);
   gem=Vector2.ClampMagnitude(gem+h*gemRate,1.35f);
   yawRate+=h*(51*Mathf.Sin(Mathf.Lerp(targetRoll,gem.x,load*.45f)-roll)-5.6f*drag*yawRate);
   pitchRate+=h*(51*Mathf.Sin(Mathf.Lerp(targetPitch,gem.y,load*.42f)-pitch)-6.7f*drag*pitchRate);
   roll=Mathf.Clamp(roll+h*yawRate,-.49f,.49f);
   pitch=Mathf.Clamp(pitch+h*pitchRate,-.3f,RaisedLimit);
  }
  Bend(torso,gravity,mass,strand,drag,softness,steps,h,reset);
  var side=torso*Quaternion.AngleAxis(roll*Mathf.Rad2Deg,Vector3.forward);
  float guard=Outside(side,pivot);
  if(pitch<guard){
   pitch=guard;pitchRate=Mathf.Max(0,pitchRate);
   yawRate*=Mathf.Exp(-dt*1.3f);
  }
  // Distribute the swing across individual rings without stretching the
  // chain. The three bones weighted to the jewel share one rigid rotation.
  // Limited bend around the contact-safe swing. The three end bones
  // share one attitude and the same angular clearance as the last link.
  float margin=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.57f,guard));
  for(int i=0;i<links.Length;i++){
   int j=Mathf.Min(i,Cord-1);
   var flex=curve[j];
   if(j>0&&j<Cord-1)flex=(curve[j-1]+2*flex+curve[j+1])*.25f;
   float yaw=roll+flex.x*margin;
   float tilt=Mathf.Max(guard,pitch+flex.y*.70f*margin);
   var q=torso*Quaternion.AngleAxis(yaw*Mathf.Rad2Deg,Vector3.forward)
     *Quaternion.AngleAxis(-tilt*Mathf.Rad2Deg,Vector3.right);
   links[i].rotation=q*rest[i];
  }
 }
}
}
