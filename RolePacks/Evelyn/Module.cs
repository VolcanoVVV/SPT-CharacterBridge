using System.Collections.Generic;
using UnityEngine;
namespace CharacterBridge {
public sealed class EvelynModule : RoleModule {
 static readonly int[] required={140,141,142,143,144,145,146,147,148,149,150,151,152,153,154,155,156,
  160,161,162,163,164,165,166,167,168,169,198,199,200,201,202,203,207,208,209,210,
  228,229,230,231,232,233,234,235,236,237,238,240,241,242,243,244,246,247,248,249,
  277,278,279,281,282,283,251,252,253,254,255,256,257,258,259,260,261,263,264,265,266,267,269,270,271,272};
 public override RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> bones){
  // Require the named guides exported by the new recipe. Older builds keep stock dynamics.
  var data=rig.P.art?.role?.performance;
  if(data?.panels==null||!System.Array.Exists(data.panels,p=>System.Array.IndexOf(p.bones,"pmx_b145")>=0))return null;
  var guided=new HashSet<string>();
  foreach(var n in rig.P.secondary)if(!string.IsNullOrEmpty(n.guide))guided.Add(n.bone);
  foreach(int i in required)if(!guided.Contains("pmx_b"+i))return null;
  for(int i=274;i<=276;i++)if(!bones.ContainsKey("pmx_b"+i))return null;
  return new EvelynFit(rig,bones);
 }
 public override void Tune(MotionNode n,JointSettings j){
  if(string.IsNullOrEmpty(n.guide)||!n.bone.StartsWith("pmx_b")||!int.TryParse(n.bone.Substring(5),out int i))return;
  void Limit(float angle,float hz,float damping,float bend,float drive){
   j.limitChain=true;j.cone=angle;j.Tune(hz,damping,bend,drive);
  }
  if(i>=140&&i<=145)Limit(7,6.5f,.78f,6,.34f);
  else if(i>=146&&i<=156)Limit(13,5.1f,.72f,12,.43f);
  else if(i==192||i==193||i==194||i==157)Limit(13,5.5f,.69f,12,.46f);
  else if(i==159)Limit(7,6,.78f,6,.29f);
  else if(i>=184&&i<=189)Limit(15,5,.68f,11,.4f);
  else if(i>=207&&i<=210)Limit(16,5,.68f,14,.5f);
  else if(i==228||i==229||i==251||i==252)Limit(6,6.8f,.79f,5,.25f);
 }
}
// Fit in moving bind frames. Write only guided auxiliary pivots, before the SDK
// panel pass. Their unmodified locals are reinstated by SecondaryMotion each step.
sealed class EvelynFit : RoleMotion {
 struct Pin {
  public Transform t;
  public Matrix4x4 bind;
  public Vector3 rest;
  public Matrix4x4 Frame=>t.localToWorldMatrix*bind;
  public Pin(Transform t,Matrix4x4 b){this.t=t;bind=b;rest=b.inverse.GetColumn(3);}
 }
 readonly Pin head,body;
 readonly Pin[] aux=new Pin[285];
 readonly Pin[] tips=new Pin[2],hands=new Pin[2],arms=new Pin[2],elbows=new Pin[2],legs=new Pin[2],knees=new Pin[2];
 public EvelynFit(Rig rig,Dictionary<string,Transform> bones){
  var list=rig.Skin.bones;var bp=rig.Skin.sharedMesh.bindposes;
  Pin Read(string n){var t=bones[n];return new Pin(t,bp[System.Array.IndexOf(list,t)]);}
  head=Read("head");body=Read("spine_05");
  foreach(var pair in bones)if(pair.Key.StartsWith("pmx_b")&&int.TryParse(pair.Key.Substring(5),out int i)&&i>=0&&i<aux.Length)
   aux[i]=Read(pair.Key);
  for(int i=0;i<2;i++){
   string side=i==0?"_l":"_r";
   tips[i]=Read("middle_03"+side);hands[i]=Read("hand"+side);arms[i]=Read("upperarm"+side);elbows[i]=Read("lowerarm"+side);
   legs[i]=Read("thigh"+side);knees[i]=Read("calf"+side);
  }
 }
 static float Ramp(float a,float b,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,v));
 static Vector3 Line(Vector3 a,Vector3 b,Vector3 p){
  var d=b-a;return a+d*Mathf.Clamp01(Vector3.Dot(p-a,d)/Mathf.Max(1e-8f,d.sqrMagnitude));
 }
 static void Outside(ref Vector3 p,Vector3 center,float r){
  var d=p-center;float q=d.sqrMagnitude;
  if(q<r*r&&q>1e-10f)p=center+d*(r/Mathf.Sqrt(q));
 }
 public override void AfterSprings(bool active){
  if(!active)return;
  var h=head.Frame;var ih=h.inverse;var s=body.Frame;var inv=s.inverse;
  for(int i=140;i<=156;i++){
   var n=aux[i];var p=ih.MultiplyPoint3x4(n.t.position);
   bool bang=i<=145;
   float drop=Ramp(1.663f,1.59f,n.rest.y);
   var normal=bang?Vector3.forward:new Vector3(Mathf.Sign(n.rest.x)*.78f,0,.63f);
   var delta=p-n.rest;
   float gap=Vector3.Dot(delta,normal);
   // Thin triangular tips extend past the last solver node.
   float clearance=(bang?.011f:.007f)*drop;
   if(i==142||i==145||i==148||i==156){
    var restTip=i==142?new Vector3(-.039f,1.558f,.043f):
     i==145?new Vector3(.008f,1.559f,.047f):
     i==148?new Vector3(.048f,1.51f,.019f):new Vector3(-.043f,1.533f,.035f);
    var current=ih.MultiplyPoint3x4(n.Frame.MultiplyPoint3x4(restTip));
    clearance=Mathf.Max(clearance,Mathf.Min(.016f,clearance+gap-Vector3.Dot(current-restTip,normal)));
   }
   if(gap<clearance)p+=normal*(clearance-gap);
   if(!bang&&n.rest.y<1.55f){
    var v=inv.MultiplyPoint3x4(h.MultiplyPoint3x4(p));
    var neck=inv.MultiplyPoint3x4(head.t.position);
    Outside(ref v,Line(new Vector3(0,1.438f,-.045f),neck,v),.067f);
    int side=i<150?1:0;
    var shoulder=inv.MultiplyPoint3x4(arms[side].t.position);
    Outside(ref v,Line(new Vector3(0,1.438f,-.045f),shoulder,v),.078f);
    p=ih.MultiplyPoint3x4(s.MultiplyPoint3x4(v));
   }
   n.t.position=h.MultiplyPoint3x4(p);
  }
  for(int k=0;k<2;k++){
   float sign=k==0?-1:1;
   int first=k==0?228:251;
   var shoulder=inv.MultiplyPoint3x4(arms[k].t.position);
   var elbow=inv.MultiplyPoint3x4(elbows[k].t.position);
   var dir=(elbow-shoulder).normalized;
   float raised=Ramp(-.84f,.08f,dir.y);
   float overhead=Ramp(.02f,.55f,dir.y);
   float behind=Ramp(-.1f,-.8f,dir.z);
   // Spread lift across the lapel and move it behind a raised arm.
   for(int j=0;j<6;j++){
    var n=aux[first+j];var p=inv.MultiplyPoint3x4(n.t.position);
    if(j<=1){
     float lift=(1-overhead)*(j==0?.054f:.068f);
     p.y=Mathf.Max(p.y,shoulder.y+lift);
     p.z-=overhead*(j==0?.036f:.030f);
     if(j==0){
      p.z-=.008f;
      p.x=sign*Mathf.Max(.042f,p.x*sign);
     }
    }else{
     float weight=j==2?1:j==3?.92f:j==4?.65f:.36f;
     var axis=Line(shoulder,elbow,p);
     float front=1-overhead;
     float near=1-Ramp(.055f,.121f,(p-axis).magnitude);
     p.y+=weight*near*raised*front*.027f;
     p.z-=weight*(overhead*.026f+behind*.022f);
     var delta=p-axis;
     if(delta.sqrMagnitude<.0049f){
      var normal=new Vector3(.19f*sign,.65f*front,front*(j<4?.58f:-.45f)-overhead);
      var aim=(delta+.04f*normal).normalized;
      p+=aim*(.07f-delta.magnitude);
     }
    }
    // When the arm is over the head, gravity keeps the garment behind it.
    // Blend down the excessive rise inherited from the rotating clavicle.
    float ceiling=n.rest.y+.038f+.012f*j;
    p.y-=Mathf.Max(0,p.y-ceiling)*overhead*.76f;
    n.t.position=s.MultiplyPoint3x4(p);
   }
   // A swept-back elbow takes the loose sleeve with it.
   var cuff=aux[k==0?246:269];
   var rear=inv.MultiplyPoint3x4(cuff.t.position);
   var nearest=Line(shoulder,elbow,rear);
   float nearArm=1-Ramp(.06f,.166f,(nearest-rear).magnitude);
   rear.z-=behind*nearArm*.064f;
   cuff.t.position=s.MultiplyPoint3x4(rear);
   // A backward swing can cross the entire sleeve between two pivots.
   var wrist=inv.MultiplyPoint3x4(hands[k].t.position);
   for(int j=0;j<3;j++){
    var n=aux[(k==0?246:269)+j];var v=inv.MultiplyPoint3x4(n.t.position);
    var q=Line(elbow,wrist+(wrist-elbow).normalized*.09f,v);var d=v-q;
    float proximity=1-Ramp(.069f,.18f,new Vector2(d.x,d.y).magnitude);
    float rearArm=Ramp(-.06f,-.22f,q.z);
    float push=proximity*rearArm*Mathf.Clamp(.12f+d.z,0,.085f);
    n.t.position-=s.MultiplyVector(Vector3.forward*push);
   }
   // The hand can get past the sleeve and enter the adjoining back
   // panel. Spread its contact over both edges instead of a single node.
   var palm=inv.MultiplyPoint3x4(tips[k].t.position);
   float sleeve=Ramp(-.097f,-.235f,palm.z);
   if(sleeve>0){
    for(int j=0;j<5;j++){
     var n=aux[first+12+j];var v=inv.MultiplyPoint3x4(n.t.position);
     float area=1-Ramp(.10f,.26f,new Vector2(v.x-palm.x,v.y-palm.y).magnitude);
     float push=sleeve*area*Mathf.Clamp(.095f+v.z-palm.z,0,.075f);
     n.t.position-=s.MultiplyVector(Vector3.forward*push);
    }
    // Use the distal finger instead of extrapolating the forearm through a bent wrist.
    for(int j=6;j<=10;j++){
     var n=aux[first+j];var v=inv.MultiplyPoint3x4(n.t.position);
     var near=Line(elbow,palm,v);
     float area=1-Ramp(.055f,.21f,new Vector2(v.x-near.x,v.y-near.y).magnitude);
     float push=sleeve*area*Mathf.Clamp(.08f+v.z-near.z,0,.08f);
     n.t.position-=s.MultiplyVector(Vector3.forward*push);
    }
    var end=aux[k==0?249:272];
    var tip=inv.MultiplyPoint3x4(end.t.position);
    float patch=1-Ramp(.065f,.19f,new Vector2(tip.x-palm.x,tip.y-palm.y).magnitude);
    end.t.position-=s.MultiplyVector(Vector3.forward*(sleeve*patch*Mathf.Clamp(.075f+tip.z-palm.z,0,.08f)));
   }
   var thigh=inv.MultiplyPoint3x4(legs[k].t.position);
   var shin=inv.MultiplyPoint3x4(knees[k].t.position);
   // Resolve the width between cloth strips too. Near a fold, projecting
   // onto depth preserves which side the garment was draped on.
   void Drape(int index,float spread,float travel,bool outer){
    var n=aux[index];var v=inv.MultiplyPoint3x4(n.t.position);
    float Need(Vector3 from,Vector3 to,float radius,float pad){
     var d=to-from;var r=v-from;
     float t=Mathf.Clamp01((d.x*r.x+d.y*r.y)/Mathf.Max(1e-6f,d.x*d.x+d.y*d.y));
     var diff=r-t*d;float dist=Mathf.Sqrt(diff.x*diff.x+diff.y*diff.y);
     return (1-Ramp(radius*.74f,radius+spread,dist))*Mathf.Max(0,pad+diff.z);
    }
    float push=Need(thigh,shin,.095f,.113f);
    float hand=Ramp(-.039f,-.148f,Mathf.Min(elbow.z,Mathf.Min(wrist.z,palm.z)));
    push=Mathf.Max(push,hand*Mathf.Max(Need(elbow,wrist,.066f,.086f),Need(wrist,palm,.067f,.078f)));
    if(outer)push=Mathf.Max(push,Ramp(-.02f,-.14f,elbow.z)*Need(shoulder,elbow,.056f,.066f));
    n.t.position-=s.MultiplyVector(Vector3.forward*Mathf.Min(push,travel));
   }
   for(int j=4;j<=10;j++)Drape(first+j,.078f,j<6?.032f:.065f,true);
   for(int j=12;j<=16;j++)Drape(first+j,.124f,.067f,false);
   for(int j=0;j<3;j++)Drape((k==0?281:277)+j,.067f,.055f,false);
   int ring=k==0?209:207;
   var hip=thigh;var knee=shin;
   for(int j=0;j<2;j++){
    var n=aux[ring+j];var p=inv.MultiplyPoint3x4(n.t.position);
    var axis=Line(hip,knee,p);var before=p;
    var outwards=new Vector3(sign,0,0);
    float lack=(j==0?.087f:.096f)-(p-axis).magnitude;
    if(lack>0)p+=outwards* Mathf.Min(.023f,lack);
    Outside(ref p,axis,j==0?.087f:.096f);
    n.t.position=s.MultiplyPoint3x4(before+Vector3.ClampMagnitude(p-before,j==0?.011f:.028f));
   }
   // Hair tips lie below their last PMX rigid bodies. Keep a finite
   // contact patch in front of the animated shoulder seam.
   void Tip(int bone,float x,float y,float z){
    var n=aux[bone];
    var v=inv.MultiplyPoint3x4(n.Frame.MultiplyPoint3x4(new Vector3(x,y,z)));
    var inner=inv.MultiplyPoint3x4(aux[first].t.position)+new Vector3(0,-.023f,.041f);
    var outer=inv.MultiplyPoint3x4(aux[first+1].t.position)+new Vector3(0,-.024f,.044f);
    var neck=inv.MultiplyPoint3x4(head.t.position);
    var axis=Line(inner,outer,v);var before=v;
    Outside(ref v,Line(new Vector3(0,1.44f,-.045f),neck,v),.066f);
    var delta=v-axis;
    if(delta.sqrMagnitude<.0036f){
     float weight=1-Ramp(.029f,.060f,delta.magnitude);
     v.z+=weight*Mathf.Max(0,.038f-delta.z);
     v.y+=weight*.012f;
    }
    var mid=Line(inner,outer,v);
    if(v.z>mid.z-.037f){
     float r=1-Ramp(.036f,.079f,Vector3.Distance(v,mid));
     v.z+=Mathf.Max(0,mid.z+.054f-v.z)*r;
    }
    var forearm=Line(elbow,wrist,v);
    var upper=Line(shoulder,elbow,v);
    if((v-upper).sqrMagnitude<(v-forearm).sqrMagnitude)forearm=upper;
    var clearance=v-forearm;
    if(clearance.sqrMagnitude<.0064f){
     var front=inv.MultiplyVector(h.MultiplyVector(Vector3.forward)).normalized;
     v+=front*Mathf.Min(.042f,.08f-clearance.magnitude);
    }
    var correction=Vector3.ClampMagnitude(v-before,.053f);
    var offset=s.MultiplyVector(correction);
    var pivot=n.t.position;
    var tip=s.MultiplyPoint3x4(before);
    n.t.rotation=Quaternion.RotateTowards(n.t.rotation,Quaternion.FromToRotation(tip-pivot,tip-pivot+offset)*n.t.rotation,26f);
    n.t.position+=offset*.57f;
   }
   if(k==0){Tip(153,-.015f,1.452f,.024f);Tip(154,-.049f,1.473f,-.005f);}
   else Tip(149,.036f,1.477f,.012f);
  }
  // The knot and braid move with the head. Keep the train behind
  // the central cloth strip during back bends.
  var a=inv.MultiplyPoint3x4(aux[274].t.position);
  var b=inv.MultiplyPoint3x4(aux[275].t.position);
  var c=inv.MultiplyPoint3x4(aux[276].t.position);
  var left=inv.MultiplyPoint3x4(aux[281].t.position);
  var right=inv.MultiplyPoint3x4(aux[277].t.position);
  for(int j=0;j<10;j++){
   var n=aux[160+j];var v=inv.MultiplyPoint3x4(n.t.position);
   var start=v.y>b.y?a:b;var end=v.y>b.y?b:c;
   float slope=(end.z-start.z)/Mathf.Max(.055f,start.y-end.y);
   float wall=start.z+Mathf.Max(0,start.y-v.y)*Mathf.Clamp(slope,-.8f,.2f)-.048f;
   if(j>=2){
    var center=Vector3.Lerp(left,right,Mathf.InverseLerp(left.x,right.x,v.x));
    wall-=Ramp(1.35f,1.18f,v.y)*Mathf.Clamp(c.z-center.z,0,.095f);
   }
   float push=Mathf.Clamp(v.z-wall,0,j==0?.009f:.025f);
   n.t.position-=s.MultiplyVector(Vector3.forward*push);
  }
  // A forearm crossing the chest compresses the tie toward the shirt.
  // Sample the unsupported end as well as the last simulated joint.
  float press=0,lower=0;
  for(int i=0;i<2;i++){
   var arm=inv.MultiplyPoint3x4(arms[i].t.position);
   var elbow=inv.MultiplyPoint3x4(elbows[i].t.position);
   var wrist=inv.MultiplyPoint3x4(hands[i].t.position);
   var finger=inv.MultiplyPoint3x4(tips[i].t.position);
   float Pressure(float height){
    var v=new Vector3(0,height,.131f);
    float d=Mathf.Min(Vector3.Distance(v,Line(arm,elbow,v)),Vector3.Distance(v,Line(elbow,wrist,v)));
    d=Mathf.Min(d,Vector3.Distance(v,Line(wrist,finger,v)));
    return 1-Ramp(.043f,.102f,d);
   }
   press=Mathf.Max(press,Pressure(1.30f));
   lower=Mathf.Max(lower,Mathf.Max(Pressure(1.225f),Pressure(1.167f)));
  }
  for(int j=1;j<=6;j++){
   var n=aux[197+j];var v=inv.MultiplyPoint3x4(n.t.position);
   float tight=j<=4?press:Mathf.Max(press*.74f,lower);
   float limit=n.rest.z+(j<=4?.006f:.007f);
   v.z=Mathf.Lerp(Mathf.Max(v.z,limit),limit-(j==6?.027f:j==5?.016f:.006f),tight);
   if(j==6){
    var axis=s.MultiplyVector(Vector3.right).normalized;
    n.t.rotation=Quaternion.AngleAxis(16*lower,axis)*n.t.rotation;
   }
   n.t.position=s.MultiplyPoint3x4(v);
  }
 }
}
}
