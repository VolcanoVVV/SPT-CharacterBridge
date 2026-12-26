using System;
using System.Collections.Generic;
using UnityEngine;
using M=CharacterBridge.MotionMath;

namespace CharacterBridge {
// PMX v1.4 has a 16-column, 12-row skirt. Several columns also parent
// cape panels and ties, so do not traverse entire subtrees as skirt chains.
internal sealed class DaniyaDrape : RoleMotion {
 const int Columns=16,Rows=12;
 // Static weave and per-row state. Each row shares the same waist blend
 // and angular lag across all sixteen columns.
 struct Pleat {
  public float x,z;
  public Vector3 pivot;
 }
 struct Band {
  public float blend,loose,edge,upper,along,cross,flow,sweep,open,taper;
  public Vector3 gust;
  public Quaternion swivel,pose;
 }
 readonly Pleat[] pleats=new Pleat[Columns];
 readonly Band[] bands=new Band[Rows];
 readonly Transform[] panel=new Transform[Columns*Rows];
 readonly Vector3[] rest=new Vector3[Columns*Rows],local=new Vector3[Columns*Rows];
 readonly Quaternion[] bind=new Quaternion[Columns*Rows];
 readonly Transform hip,waist;
 readonly Vector3[] shape=new Vector3[Columns*Rows],smooth=new Vector3[Columns*Rows];
 readonly Quaternion[] panelTurn=new Quaternion[Columns*Rows];
 readonly DaniyaPendant metal;
 readonly Transform chest;
 readonly Matrix4x4 chestBind;
 readonly BowEdge[] edges;
 struct BowEdge {
  public Transform hinge;
  public Vector3 point,rest;
  public float allowance;
 }
 Quaternion priorHip;
 float twist,spin,trail,trailSpeed;
 Vector3 breeze,carry;
 float stepTime;bool restart;
 float clock,airGain;
 Quaternion airFrame;
 public static float WindGain=1;

 static float Gust(float t)=>.62f*Mathf.Sin(t*1.62f)+.26f*Mathf.Sin(t*2.71f+.7f)+.12f*Mathf.Sin(t*4.08f+1.42f);
 // Seven authored phase offsets plus the pendant. Cache only exact matches
 // within this step. New delays beyond capacity retain the original calculation.
 readonly (float delay,Vector3 air)[] airSamples=new (float,Vector3)[8];
 int sampled;
 public override Vector3 Airflow(float delay){
  for(int i=0;i<sampled;i++)if(airSamples[i].delay==delay)return airSamples[i].air;
  float t=clock-delay;
  var air=airFrame*(new Vector3(Gust(t),.17f*Gust(t+.97f),-.37f*Gust(t*.89f-.47f))*airGain);
  if(sampled<airSamples.Length)airSamples[sampled++]=(delay,air);
  return air;
 }
 public float ChainSwing=>metal.Roll;
 public float ChainPitch=>metal.Pitch;
 readonly Transform[] pendant=new Transform[13];
 readonly Vector3[] chainRest=new Vector3[13];
 readonly Vector3[] chainLocal=new Vector3[13];
 readonly Quaternion hipAxis,waistAxis;
 readonly Vector3 belt;
 readonly Leg left,right;
 readonly float[] angles=new float[Columns],speeds=new float[Columns];
 readonly float[] targets=new float[Columns],spreadTargets=new float[Columns];
 Vector3 previous,velocity,drift,wind;
 bool ready;
 struct Leg {
  public Transform a,b;
  public Vector3 start,axis;
  public Vector3 Read(Quaternion inv){
   return (inv*(b.position-a.position)).normalized;
  }
 }
 public DaniyaDrape(Rig rig,Dictionary<string,Transform> bones){
  var all=rig.Skin.bones;var bp=rig.Skin.sharedMesh.bindposes;
  Matrix4x4 Pose(Transform t)=>bp[Array.IndexOf(all,t)].inverse;
  Vector3 Point(Transform t)=>Pose(t).GetColumn(3);
  Contacts=DaniyaContacts.Build(rig,bones);
  metal=new DaniyaPendant(rig,bones);
  chest=bones["spine_05"];chestBind=Pose(chest);
  // Extend the support to the actual fabric edge beyond the last joint.
  BowEdge Edge(int id,Vector3 point,float gap){
   var hinge=bones["aux_"+id];
   return new BowEdge{hinge=hinge,rest=point,point=Pose(hinge).inverse.MultiplyPoint3x4(point),allowance=gap};
  }
  edges=new BowEdge[6];
  for(int side=0;side<2;side++){
   int x=side==0?-1:1;
   edges[side*3]=Edge(131+side*5,new Vector3(x*.082f,1.298f,.064f),.0015f);
   edges[side*3+1]=Edge(133+side*5,new Vector3(x*.103f,1.288f,.050f),.0015f);
   edges[side*3+2]=Edge(177+side*5,new Vector3(x*.034f,1.182f,.096f),.001f);
  }
  hip=bones["pelvis"];waist=bones["spine_01"];
  hipAxis=Quaternion.Inverse(Pose(hip).rotation);waistAxis=Quaternion.Inverse(Pose(waist).rotation);
  belt=Point(waist)-Point(hip);
  Leg Read(string side){
   var a=bones["thigh_"+side];var b=bones["calf_"+side];
   return new Leg{a=a,b=b,start=Point(a)-Point(hip),axis=(Point(b)-Point(a)).normalized};
  }
  left=Read("l");right=Read("r");
  for(int i=0;i<pendant.Length;i++){
   var t=pendant[i]=bones["aux_"+(377+i)];
   chainRest[i]=Point(t)-Point(hip);chainLocal[i]=t.localPosition;
  }
  for(int i=0;i<panel.Length;i++){
   var t=panel[i]=bones["aux_"+(185+i)];
   if(t.parent!=(i<Columns?waist:panel[i-Columns]))throw new ArgumentException("Daniya hem parent "+i);
   rest[i]=Point(t)-Point(hip);local[i]=t.localPosition;bind[i]=t.localRotation;
  }
  for(int c=0;c<Columns;c++){
   float theta=c*Mathf.PI/8,x=-Mathf.Sin(theta),z=Mathf.Cos(theta);
   var pivot=Vector3.Lerp(rest[Columns+c],rest[3*Columns+c],.57f);
   if(z<0)pivot=Vector3.Lerp(pivot,x<0?left.start:right.start,.32f);
   pleats[c]=new Pleat{x=x,z=z,pivot=pivot};
  }
  for(int row=0;row<Rows;row++){
   float band=1-Ease(2,8,row);
   bands[row]=new Band{blend=Ease(0,5,row),loose=Ease(.2f,11,row),edge=Ease(2,4,row),
    open=Ease(1,4.8f,row),taper=1-.55f*Ease(6,10,row),
    upper=Ease(2,4,row)*(1-Ease(5,8,row)),along=.39f+.17f*band,cross=.13f+.12f*band};
  }
 }
 public void ResetChain(){
  for(int i=0;i<pendant.Length;i++)if(pendant[i])pendant[i].localPosition=chainLocal[i];
 }
 public void ClearPendant(){
  // Keep the swinging metal chain outside the front pleat when the waist bends.
  Quaternion h=hip.rotation*hipAxis;
  var front=h*Vector3.forward;
  for(int i=3;i<pendant.Length;i++){
   var link=pendant[i];
   int row=Mathf.Clamp(Mathf.RoundToInt((i-3)*.6f),0,6)*Columns;
   var guard=panel[row].position+h*(chainRest[i]-rest[row]);
   float gap=Vector3.Dot(guard-link.position,front)+.004f;
   if(gap>0)link.position+=front*Mathf.Min(.007f,gap)*Ease(2,6,i);
  }
 }
 public override void Restore(){
  Contacts.Restore();ResetChain();
  ready=false;
  for(int i=0;i<panel.Length;i++)if(panel[i])panel[i].SetLocalPositionAndRotation(local[i],bind[i]);
 }
 static float Pitch(Vector3 v)=>Mathf.Atan2(v.z,-v.y)*Mathf.Rad2Deg;
 static float Ease(float lo,float hi,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(lo,hi,x));
 public override void AfterSprings(bool active){
  if(!active||!Contacts.Active){ClearPendant();restart=true;return;}
  // Limit inward motion in the chest frame. Preserve lateral movement and
  // use only rotations, so both the upper knot and the link lengths stay pinned.
  var body=chest.localToWorldMatrix*chestBind.inverse;
  var front=body.MultiplyVector(Vector3.forward);
  var side=body.MultiplyVector(Vector3.right);
  foreach(var edge in edges){
   var t=edge.hinge;
   var current=t.TransformPoint(edge.point);
   var restPoint=body.MultiplyPoint3x4(edge.rest);
   var n=(front+Mathf.Sign(edge.rest.x)*.29f*side).normalized;
   float miss=Vector3.Dot(restPoint-current,n)+edge.allowance*front.magnitude;
   if(miss<=0)continue;
   var lever=current-t.position;
   var delta=Quaternion.FromToRotation(lever,lever+n*miss*1.55f);
   t.rotation=Quaternion.RotateTowards(Quaternion.identity,delta,17)*t.rotation;
  }
  metal.Step(stepTime,restart,Contacts.Level,Airflow(.32f));
  restart=false;
 }
 public override void BeforeSprings(float dt,float strength,bool jump){
  ResetChain();
  Quaternion h=hip.rotation*hipAxis,inv=Quaternion.Inverse(h),w=waist.rotation*waistAxis;
  var origin=hip.position;
  var l=left.Read(inv);var r=right.Read(inv);
  float pl=Mathf.Clamp(Pitch(l)-Pitch(left.axis),-55,100);
  float pr=Mathf.Clamp(Pitch(r)-Pitch(right.axis),-55,100);
  jump|=!ready||strength<=0;
  stepTime=dt;restart|=jump;
  if(jump)clock=0;else clock+=Mathf.Min(.12f,dt);
  airGain=WindGain*Ease(0,.8f,clock);
  airFrame=h;sampled=0;
  float windPhase=Gust(clock-.16f);
  var skirtWind=airGain*new Vector3(.034f*windPhase,.003f*Gust(clock+.72f),-.010f*Gust(clock*.89f));
  float yaw=0;
  if(!jump&&dt>0){
   var turn=inv*priorHip*Vector3.forward;
   yaw=Mathf.Clamp(Mathf.Atan2(turn.x,turn.z),-.32f,.32f);
  }
  priorHip=h;
  var v=jump||dt<=0?Vector3.zero:Vector3.ClampMagnitude((origin-previous)/dt,5);
  if(jump){drift=wind=breeze=carry=Vector3.zero;twist=spin=trail=trailSpeed=0;}
  if(!jump)spin+=yaw*10;
  if(!jump&&dt>0)wind-=Vector3.ClampMagnitude(inv*(v-velocity),1.5f)*.18f;
  velocity=v;previous=origin;ready=true;
  for(int col=0;col<Columns;col++){
   float x=pleats[col].x,z=pleats[col].z;
   float near=x<0?pl:pr,far=x<0?pr:pl;
   float direction=z>=0?1:-1;
   float angle=Mathf.Max(0,Mathf.Max(direction*near,direction*far*(1-Ease(0,.95f,Mathf.Abs(x)))));
   // Front pleats shield the lifted thigh. The rear is free on a forward step.
   targets[col]=direction*angle*Ease(-.18f,.58f,Mathf.Abs(z))*(z>=0?Mathf.Lerp(.46f,.68f,Ease(30,94,angle)):.72f);
   if(Mathf.Abs(z)<.05f)targets[col]=near*.19f;
   if(jump){angles[col]=targets[col];speeds[col]=0;}
  }
  // A lifted leg pulls neighboring folds. Spread the load before integration.
  for(int c=0;c<Columns;c++)spreadTargets[c]=(targets[(c+15)%16]+targets[(c+1)%16])*.5f;
  for(int c=0;c<Columns;c++)targets[c]=Mathf.Lerp(targets[c],spreadTargets[c],.23f);
  // Bounded substeps keep inertia stable on low-frequency distance LOD.
  int n=Mathf.Clamp(Mathf.CeilToInt(dt*120),1,16);
  float step=Mathf.Clamp(dt,0,.12f)/n;
  if(!jump)for(int k=0;k<n;k++){
   wind-=step*(13*wind+115*drift);
   drift=Vector3.ClampMagnitude(drift+step*wind,.046f);
   carry+=step*(97*(drift-breeze)-11*carry);breeze+=carry*step;
   spin-=step*(13*spin+90*twist);twist=Mathf.Clamp(twist+spin*step,-.26f,.26f);
   trailSpeed+=step*(86*(twist-trail)-9.4f*trailSpeed);
   trail=Mathf.Clamp(trail+step*trailSpeed,-.29f,.29f);
   for(int c=0;c<Columns;c++){
    float side=angles[(c+1)%16]+angles[(c+15)%16]-2*angles[c];
    speeds[c]+=step*(175*(targets[c]-angles[c])-15*speeds[c]+48*side);
   }
   for(int c=0;c<Columns;c++)angles[c]+=step*speeds[c];
  }
  var waistPosition=waist.position;
  float leftLift=Ease(.12f,.52f,l.z),rightLift=Ease(.12f,.52f,r.z);
  for(int row=0;row<Rows;row++){
   ref var band=ref bands[row];
   band.flow=band.loose*strength;
   band.gust=Vector3.Lerp(drift,breeze,band.loose);
   band.sweep=Mathf.Lerp(twist,trail,band.loose)*band.flow;
   band.swivel=Quaternion.AngleAxis(band.sweep*Mathf.Rad2Deg,Vector3.up);
   band.pose=Quaternion.Slerp(w,h,band.blend);
  }
  for(int c=0;c<Columns;c++){
   ref readonly var pleat=ref pleats[c];
   float x=pleat.x,z=pleat.z;
   var leg=x<0?left:right;var axis=x<0?l:r;
   float s=Mathf.Abs(x);
   float swing=targets[c];
   float lag=Mathf.Clamp(angles[c]-swing,-21,21)*strength;
   // A returning skirt may lag. On the way up do not lag into the leg.
   if(Mathf.Abs(z)>.05f)lag=z>0?Mathf.Max(0,lag):Mathf.Min(0,lag);
   swing+=lag;
   float high=Ease(50,89,Mathf.Max(0,swing)*1.5f)*Ease(.08f,.59f,z);
   float spread=Mathf.Clamp((axis.x-leg.axis.x)*Mathf.Sign(x),0,.88f)*s;
   float load=Ease(0,43,Mathf.Abs(swing));
   // Fold around the fabric at the waist, never through the hip centre.
   var pivot=pleat.pivot;
   float seated=Ease(69,89,Mathf.Max(0,x<0?pl:pr));
   var gustOffset=M.Mul(skirtWind,1-.65f*load);
   var lift=new Vector3(x*.013f,0,z*.012f);
   var opening=new Vector3(.017f*x,0,.016f*z);
   var radial=new Vector3(x,.48f,z);
   for(int row=0;row<Rows;row++){
    int i=row*Columns+c;
    float fall=Ease(.1f,9-high*2.4f,row);
    ref readonly var band=ref bands[row];
    var turn=Quaternion.Euler(-swing*fall,0,Mathf.Asin(spread)*Mathf.Rad2Deg*Mathf.Sign(x)*fall);
    var p=M.Add(pivot,M.Rotate(turn,M.Sub(rest[i],pivot)));
    p=M.Add(p,M.Mul(M.Rotate(turn,lift),load*fall));
    // Preserve both multiplications to keep the same rounding at the belt.
    p=M.Add(p,M.Mul(M.Mul(M.Rotate(turn,opening),band.open),band.taper));
    // Two response times across the weave. Pinned waistband, loose edge.
    float flow=band.flow;
    var gust=M.Add(band.gust,gustOffset);
    gust.x+=.007f*airGain*Mathf.Sin(clock*2.21f+z*1.15f+x*.9f-row*.14f);
    float sweep=band.sweep;
    var swivel=band.swivel;
    p=M.Rotate(swivel,p);
    var shift=gust;shift.y*=.25f;
    p=M.Add(p,M.Mul(shift,flow));
    float arc=(gust.x*x+gust.z*z)*.43f+sweep*x*z*.06f;
    p=M.Add(p,M.Mul(M.Mul(radial,arc),flow));
    turn=M.Compose(swivel,turn);
    // Move the front fold above the approaching thigh surface. Work in
    // pelvic space so turning the actor cannot flip the push direction.
    if(z>0&&row>=3){
     float push=0;
     for(int side=0;side<2;side++){
      var start=side==0?left.start:right.start;
      var dir=side==0?l:r;
      float along=Vector3.Dot(p-start,dir);
      float outward=side==0?leftLift:rightLift;
      if(along<0||outward<=0)continue;
      var center=start+dir*along;
      float width=Mathf.Abs(p.x-center.x);
      float radius=Mathf.Lerp(.106f,.078f,Mathf.Clamp01(along/.42f));
      if(width>=radius+.034f)continue;
      float gap=Mathf.Sqrt(Mathf.Max(0,radius*radius-width*width));
      float edge=1-Ease(radius,radius+.034f,width);
      float dy=center.y+gap-p.y;
      push=Mathf.Max(push,dy*edge*outward);
     }
     p.y+=Mathf.Min(push,.09f)*band.edge;
     // Open the side fold locally for a seated thigh, before the hem turns.
     float upper=band.upper;
     p.x+=x*(high*.019f*fall+seated*upper*.017f);
     p.y+=seated*upper*.009f;
    }
    var anchored=M.Add(waistPosition,M.Rotate(w,M.Sub(rest[i],belt)));
    var blend=band.blend;
    var q=M.Compose(band.pose,turn);
    // The belt feeds back into contact. Keep the original interpolation here.
    var world=Vector3.Lerp(anchored,M.Add(origin,M.Rotate(h,p)),blend);
    shape[i]=M.Sub(M.Rotate(inv,M.Sub(world,origin)),rest[i]);
    panelTurn[i]=q;
   }
  }
  // Filter displacement, not absolute positions. Preserve the original scallops.
  // Relax along and across the panels with continuous slopes through the waist.
  for(int pass=0;pass<3;pass++){
   var source=pass==1?smooth:shape;var dest=pass==1?shape:smooth;
   for(int i=0;i<panel.Length;i++){
    int row=i/Columns,c=i%Columns;
    if(row==0){dest[i]=source[i];continue;}
    var cross=M.Mul(M.Add(source[row*Columns+(c+1)%Columns],source[row*Columns+(c+Columns-1)%Columns]),.5f);
    var along=row==Rows-1?source[i]:M.Mul(M.Add(source[i-Columns],source[i+Columns]),.5f);
    ref readonly var band=ref bands[row];
    var v0=source[i];
    var relaxed=M.Add(M.Mix(v0,along,band.along),M.Mul(M.Sub(cross,v0),band.cross));
    if(c<4||c>12)relaxed.y=Mathf.Max(relaxed.y,v0.y-.001f);
    dest[i]=relaxed;
   }
  }
  for(int i=0;i<panel.Length;i++){
   int row=i/Columns;
   var q=panelTurn[i];
   if(row>0&&row<Rows-1)q=Quaternion.Slerp(q,Quaternion.Slerp(panelTurn[i-16],panelTurn[i+16],.5f),.46f);
   panel[i].SetPositionAndRotation(M.Add(origin,M.Rotate(h,M.Add(rest[i],smooth[i]))),q);
  }
 }
}
}
