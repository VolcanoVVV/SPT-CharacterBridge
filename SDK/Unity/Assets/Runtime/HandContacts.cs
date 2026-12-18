using System;
using System.Collections.Generic;
using UnityEngine;
namespace com.volcano.characterbridge {
// Targets are animation landmarks, never physics objects. Poses are rebuilt from
// the native sample before this layer, so no rotation is integrated over time.
internal static class PadFit {
 // Bounded one-pass CCD. Weight residuals in the neighbourhood of the palm
 // so an unreachable wrist cannot fold all digits towards a distant point.
 internal static Quaternion Swing(Vector3 lever,Vector3 error,float limit,float gain){
  if(lever.sqrMagnitude<1e-8f||error.sqrMagnitude<1e-10f)return Quaternion.identity;
  var swing=Quaternion.FromToRotation(lever,lever+Vector3.ClampMagnitude(error,.45f*lever.magnitude));
  return Quaternion.SlerpUnclamped(Quaternion.identity,
   Quaternion.RotateTowards(Quaternion.identity,swing,limit),Mathf.Clamp01(gain));
 }
 // Correct lateral error freely inside the cone but do not introduce extra
 // flexion into an already deeply bent joint. Preserve extreme authored motion.
 internal static Quaternion Guard(Quaternion q,Vector3 upper,Vector3 lower,bool thumb){
  float angle=Vector3.Angle(upper,lower);
  float cap=Mathf.Max(angle,thumb?68f:94f);
  var next=q*lower;
  float excess=Vector3.Angle(upper,next)-cap;
  if(excess<=.01f)return q;
  return Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(next,upper),excess)*q;
 }
 internal static Vector3 Normal(Vector3 forward,Vector3 across,int side){
  return Vector3.Cross(forward,across).normalized*(side==0?-1:1);
 }
}
public sealed partial class Rig {
 public struct ContactSample {
  public Vector3 target,actual,thumb,thumbTarget;
  public float weight,before,after,padBefore,padAfter;
  public int digits;
 }
 public ContactSample LeftContact=>firstArm?.contact?.sample??default;
 public ContactSample RightContact=>secondArm?.contact?.sample??default;
 public bool SupportsHands=>firstArm?.contact!=null&&secondArm?.contact!=null;
 sealed class Grip {
  readonly int side;
  readonly Link wrist;
  readonly Link[] digits=new Link[15];
  readonly float width,hostWidth;
  readonly bool[] valid=new bool[5];
  Transform item;
  Vector3 last;
  float weight,settle;
  bool releasing;
  public ContactSample sample;
  public Vector3 shift;
  int sleeve=-1;
  float lastWeight;
  public void CacheSleeve(Mesh mesh){sleeve=mesh.GetBlendShapeIndex(SleeveRoom.Name(side));lastWeight=0;}
  public void Sleeve(SkinnedMeshRenderer skin,Transform forearm,float strength){
   if(sleeve<0||!skin)return;
   float next=0;
   if(strength>0&&sample.weight>0){
    var fore=wrist.dst.position-forearm.position;
    var hand=digits[6].dst.position-wrist.dst.position;
    next=100*Mathf.Clamp01(strength*sample.weight*Mathf.InverseLerp(.95f,.12f,Vector3.Dot(fore.normalized,hand.normalized)));
   }
   if(Mathf.Abs(next-lastWeight)>.001f){skin.SetBlendShapeWeight(sleeve,next);lastWeight=next;}
  }
  public Grip(int h,Link w,Dictionary<string,Link> drivers,HandProfile.Side data){
   side=h;wrist=w;width=data.width;
   for(int i=0;i<15;i++)digits[i]=drivers[HandProfile.Prefix(h)+"Digit"+(1+i/3)+(1+i%3)];
   for(int i=0;i<5;i++){
    var a=digits[3*i];var b=digits[3*i+1];var c=digits[3*i+2];
    valid[i]=b.dst.IsChildOf(a.dst)&&c.dst.IsChildOf(b.dst);
   }
   hostWidth=(digits[3].bind-digits[12].bind).magnitude;
  }
  public void Clear(){
   sample=default;weight=settle=0;releasing=false;item=null;shift=default;
  }
  Vector3 Center(bool native,float depth){
   Vector3 At(Link j)=>native?j.src.position:j.dst.position;
   var first=At(digits[3]);var fourth=At(digits[12]);
   var forward=(first+At(digits[6])+At(digits[9])+fourth)*.25f-At(wrist);
   return forward*.78f+PadFit.Normal(forward,first-fourth,side)*depth;
  }
  readonly Vector3[] pads=new Vector3[5];
  // Rotate about the palm anchor, never the wrist pivot alone. A single
  // least-squares small-angle step balances thumb opposition and the fingers.
  public void Prepare(Transform prop,float dt,HandValues settings,float scale,int quality,float ik,float participation,bool firearm){
   var pos=wrist.src.position;
   // Sample in the moving visual frame. Translation of the whole actor cancels.
   var local=Quaternion.Inverse(prop.rotation)*(pos-prop.position);
   bool changed=item!=prop||dt>.2f;
   if(changed){Clear();item=prop;}
   else if(dt>1e-5f){
    float speed=(local-last).magnitude/dt;
    if(speed>.49f){releasing=true;settle=0;}
    else if(speed<.16f){settle+=dt;if(settle>=.055f)releasing=false;}
    else settle=0;
   }
   last=local;
   var duration=settings["blend"]*.001f;
   float target=releasing?0:1;
   weight=Mathf.MoveTowards(weight,target,Mathf.Clamp(dt,0,.06f)/(duration*(releasing?.55f:1)));
   float gain=settings["palm"]*Mathf.SmoothStep(0,1,weight)*participation;
   Vector3 native=Center(true,hostWidth*.16f)*scale;
   var actual=Center(false,width*.16f+settings["depth"]*.001f);
   sample=new ContactSample{weight=gain,target=native,before=(native-actual).magnitude};
   if(quality>0&&gain>0){
    Vector3 torque=default;
    float inertia=0;
    for(int d=0;d<(quality==1?2:5);d++){
     if(!valid[d])continue;
     var c=digits[d*3+2];
     pads[d]=c.src.position+c.src.rotation*c.pad;
     var current=c.dst.position+c.dst.rotation*c.padLocal-wrist.dst.position-actual;
     var desired=(pads[d]-pos)*scale-native;
     var priority=d==0?2*settings["thumb"]:settings["fingers"];
     torque+=Vector3.Cross(current,desired)*priority;
     inertia+=current.sqrMagnitude*(d==0?2:1);
    }
    if(torque.sqrMagnitude>1e-12f&&inertia>1e-6f){
     var rot=Quaternion.AngleAxis(Mathf.Min(9,Mathf.Rad2Deg*torque.magnitude/inertia)*gain*ik,torque.normalized);
     wrist.dst.rotation=rot*wrist.dst.rotation;
     actual=rot*actual;
    }
   }
   shift=Vector3.ClampMagnitude(native-actual,Mathf.Min(.065f,width*1.15f))*(firearm?settings["palm"]:gain);
  }
  public Vector3 WorldShift(float depth){
   return Vector3.ClampMagnitude(Center(true,hostWidth*.16f)-Center(false,width*.16f+depth),Mathf.Min(.065f,width*1.15f));
  }
  public Vector3 NativeGrip=>wrist.src.position+Center(true,hostWidth*.16f);
  public Vector3 DisplayGrip(float depth)=>wrist.dst.position+Center(false,width*.16f+depth);
  public void Finish(Vector3 pivot,Vector3 offset,float scale,float ik,HandValues values,int quality){
   Vector3 Map(Vector3 point)=>point+offset+(point-pivot)*((scale-1)*ik);
   var target=Map(wrist.src.position)+sample.target*(Mathf.Lerp(1,scale,ik)/scale);
   var actual=wrist.dst.position+Center(false,width*.16f+values["depth"]*.001f);
   sample.target=target;sample.actual=actual;sample.after=(target-actual).magnitude;
   if(sample.weight<=0||quality==0)return;
   float strength=sample.weight*ik;
   var residual=Vector3.ClampMagnitude(target-actual,.008f);
   for(int d=0;d<(quality==1?2:5);d++){
    var a=digits[d*3];var b=digits[d*3+1];var c=digits[d*3+2];
    if(!valid[d])continue;
    // Follow the last segment as well as the proximal direction. Use calibrated
    // distal axes to keep open and pointing poses from acquiring extra curl.
    var u=b.src.position-a.src.position;var v=c.src.position-b.src.position;
    float curl=Vector3.Angle(u,v);
    float gain=(d==0?values["thumb"]:values["fingers"])*strength;
    gain*=d==0?1:Mathf.Lerp(.22f,1,Mathf.InverseLerp(4,35,curl));
    var nativePad=pads[d];
    var goal=Map(nativePad)-(target-actual)+residual;
    var end=c.dst.position+c.dst.rotation*c.padLocal;
    var error=goal-end;
    sample.padBefore+=error.magnitude;
    var qa=PadFit.Swing(end-a.dst.position,error,d==0?19:10,gain);
    a.dst.rotation=qa*a.dst.rotation;
    end=a.dst.position+qa*(end-a.dst.position);
    var qb=PadFit.Swing(end-b.dst.position,goal-end,d==0?11:8,gain);
    qb=PadFit.Guard(qb,b.dst.position-a.dst.position,c.dst.position-b.dst.position,d==0);
    var candidate=b.dst.position+qb*(end-b.dst.position);
    if((candidate-goal).sqrMagnitude>(end-goal).sqrMagnitude)qb=Quaternion.identity;
    b.dst.rotation=qb*b.dst.rotation;
    end=b.dst.position+qb*(end-b.dst.position);
    sample.padAfter+=(goal-end).magnitude;sample.digits++;
    if(d==0){sample.thumb=end;sample.thumbTarget=goal;}
   }
  }
 }
 void SetupContacts(Dictionary<string,Link> linksByName,Dictionary<string,(Transform,Matrix4x4)> refs){
  if(firstArm==null||secondArm==null)return;
  var data=HandProfile.Resolve(P,Skin);if(data==null)return;
  var drivers=new Dictionary<string,Link>();
  foreach(var j in P.joints)drivers[j.driver]=linksByName[j.source];
  var arms=new[]{firstArm,secondArm};
  for(int h=0;h<2;h++){
   string key=HandProfile.Prefix(h);
   if(arms[h].c.src.name!=key+"Palm")return;
   for(int k=1;k<=5;k++)for(int j=1;j<=3;j++)
    if(!drivers.ContainsKey(key+"Digit"+k+j))return;
   for(int i=1;i<=5;i++){
    var b=drivers[key+"Digit"+i+"2"];var c=drivers[key+"Digit"+i+"3"];
    c.pad=Quaternion.Inverse(refs[c.src.name].Item2.rotation)*(c.bind-b.bind)*.68f;
    c.padLocal=Quaternion.Inverse(c.dst.rotation)*(c.dst.position-b.dst.position)*.68f;
   }
  }
  for(int h=0;h<2;h++)arms[h].contact=new Grip(h,arms[h].c,drivers,data.sides[h]);
 }
 Mesh contactMesh;
 void Sleeves(float gain){
  if(!SupportsHands)return;
  var mesh=Skin.sharedMesh;
  if(!mesh)return;
  if(mesh!=contactMesh){
   firstArm.contact.CacheSleeve(mesh);secondArm.contact.CacheSleeve(mesh);contactMesh=mesh;
  }
  firstArm.contact.Sleeve(Skin,firstArm.b.dst,gain);
  secondArm.contact.Sleeve(Skin,secondArm.b.dst,gain);
 }
 public void ClearContacts(){
  if(firstArm?.contact?.sample.weight>0||secondArm?.contact?.sample.weight>0)Sleeves(0);
  firstArm?.contact?.Clear();secondArm?.contact?.Clear();
 }
 Transform prop;
 HandValues tuning;
 int precision;
 float step;
 public void UpdateContacts(Transform visual,float height,float size,HandValues values,float dt,int detail,MotionContacts.Quality quality){
  if(!visual){UpdateHeldPose(height,size);return;}
  UpdateInteraction(visual,HoldMotion.Shared,height,size,values,dt,detail,quality);
 }
 public void UpdateMeleeContacts(Transform visual,HandValues values,float dt,int detail,MotionContacts.Quality quality){
  UpdateInteraction(visual,HoldMotion.Melee,1,0,values,dt,detail,quality);
 }
}
}
