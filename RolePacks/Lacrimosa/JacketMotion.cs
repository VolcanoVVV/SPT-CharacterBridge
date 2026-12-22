using System;
using System.Collections.Generic;
using CharacterBridge;
using UnityEngine;

namespace LocalRoles {
 // Only present in the 0.1.7 display rig. Work entirely in the upper torso's rest frame.
 sealed class JacketMotion {
  struct Driver {
   public Transform target;
   public Vector3 p,local;
   public Quaternion rotation;
   public char kind;
  }
  readonly Driver[] points;
  readonly Transform spine,upper,fore,hand,bat,finger;
  readonly Vector3 palmDir;
  readonly Matrix4x4 torsoBind;
  readonly Vector3 shoulder,elbow,dir;
  Vector3 savedPos; Quaternion savedRot;
  bool applied;
  Matrix4x4 frame;
  Quaternion frameTurn;
  public bool Enabled=>points.Length>0&&bat;
  struct Link {public int i,j;public float length; public Vector3 delta;}
  readonly Link[] links;
  readonly Vector3[] ideals;
  readonly Vector3[] goals,positions;
  readonly Quaternion[] turns;
  readonly float[] mass;
  Vector3 slow;
  bool first=true;
  public JacketMotion(Rig rig,Dictionary<string,Transform> map){
   var skin=rig.Skin;
   var bones=skin.bones;var bind=skin.sharedMesh.bindposes;
   spine=map["spine_05"];upper=map["upperarm_r"];fore=map["lowerarm_r"];hand=map["hand_r"];
   map.TryGetValue("CoatAnchor",out bat);
   torsoBind=bind[Array.IndexOf(bones,spine)];
   Vector3 Rest(Transform t)=>bind[Array.IndexOf(bones,t)].inverse.GetColumn(3);
   shoulder=Rest(upper);elbow=Rest(fore);dir=(elbow-shoulder).normalized;
   finger=map["middle_01_r"];palmDir=(Rest(finger)-Rest(hand)).normalized;
   var list=new List<Driver>();
   for(int i=0;i<bones.Length;i++){
    var t=bones[i];var name=t.name;
    if(name.StartsWith("LQ_",StringComparison.Ordinal))
     list.Add(new Driver{target=t,p=bind[i].inverse.GetColumn(3),kind=name[3],local=t.localPosition,rotation=t.localRotation});
   }
   points=list.ToArray();
   int n=points.Length;
   positions=new Vector3[n];goals=new Vector3[n];turns=new Quaternion[n];mass=new float[n];
   var pairs=new List<Link>();
   for(int i=0;i<n;i++){
    var self=points[i];var p=self.p;
    if(self.kind=='C')mass[i]=Ease(-.145f,-.040f,p.x)*(1-.84f*Ease(.182f,.247f,p.x));
    for(int j=0;j<i;j++){
     var peer=points[j];if(self.kind=='F'||peer.kind=='F'||self.kind=='R'||peer.kind=='R'||(mass[i]+mass[j])<.001f)continue;
     var delta=p-peer.p;var len=delta.magnitude;
     if(len>.001f&&len<.087f)pairs.Add(new Link{i=i,j=j,length=len,delta=delta});
    }
   }
   links=pairs.ToArray();ideals=new Vector3[links.Length];
  }
  public void Clear(){
   if(!applied)return;
   if(bat){bat.localPosition=savedPos;bat.localRotation=savedRot;}
   foreach(var node in points)if(node.target)node.target.SetLocalPositionAndRotation(node.local,node.rotation);
   applied=false;
  }
  static float Ease(float lo,float hi,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(lo,hi,v));
  public void Fit(float dt,bool reset,float action){
   if(!Enabled||!spine||!upper||!fore||!hand||!finger)return;
   if(applied)Clear();
   var world=spine.localToWorldMatrix*torsoBind;
   frame=world;
   var body=world.inverse;
   Quaternion facing=world.rotation;
   frameTurn=facing;
   var a=body.MultiplyPoint3x4(upper.position);
   var e=body.MultiplyPoint3x4(fore.position);
   var wrist=body.MultiplyPoint3x4(hand.position);
   var u=(e-a).normalized;var f=(wrist-e).normalized;
   // Carry the shoulder swing without transferring the arm twist to the entire coat.
   var swing=Quaternion.FromToRotation(dir,u);
   var bend=Quaternion.FromToRotation(u,f);
   var normal=(u+f).normalized;
   var full=bend*swing;
   var palm=body.MultiplyPoint3x4(finger.position)-wrist;
   var cuff=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(full*palmDir,palm),65);
   var angle=Vector3.Angle(u,f);
   float fold=Ease(22,105,angle);
   float pull=Mathf.Clamp01(.50f*fold+Ease(-.72f,.6f,u.y)*.85f+.24f*Mathf.Abs(u.z));
   // Spread the pull toward the opposite collar. Keep a bounded inertial lag.
   Vector3 pivot=new Vector3(-.102f,1.24f,-.13f);
   Quaternion roll=Quaternion.Euler(0,-8f*pull,Mathf.Clamp(14*(u.y+.61f)+8*fold,-5,29));
   Vector3 shift=new Vector3(.028f*pull,.006f*pull,-.004f*pull);
   var drive=(e-elbow)*.14f;
   if(reset||first||dt<=0||dt>.12f){slow=drive;first=false;}
   else slow=Vector3.Lerp(slow,drive,1-Mathf.Exp(-dt*19));
   shift+=Vector3.ClampMagnitude(slow-drive,.013f);
   Vector3 Panel(Vector3 p)=>pivot+roll*(p-pivot)+shift;
   // Single rigid frame for both wings and the centre ornament. Move its pivot before the SDK steps the existing spring.
   savedPos=bat.localPosition;savedRot=bat.localRotation;
   var mount=body.MultiplyPoint3x4(bat.position);
   bat.SetPositionAndRotation(world.MultiplyPoint3x4(Panel(mount)),facing*roll*Quaternion.Inverse(facing)*bat.rotation);
   applied=true;
   for(int idx=0;idx<points.Length;idx++){
    var entry=points[idx];
    Vector3 p=entry.p;
    float t=Vector3.Dot(p-elbow,dir);
    bool sleeve=entry.kind=='F',seam=entry.kind=='J',pin=entry.kind=='R';
    float arc=sleeve?Ease(-.06f,.058f,t):seam?.28f:0;
    Quaternion q=Quaternion.SlerpUnclamped(Quaternion.identity,bend,arc)*swing;
    float wrap=sleeve||seam||pin?1:Ease(-.015f,.238f,p.x+.32f*Mathf.Max(0,p.z+.07f));
    Vector3 moving=e+q*(p-elbow);
    float d=Vector3.Dot(moving-e,normal);
    if(sleeve&&t>.135f){
     var lip=Quaternion.SlerpUnclamped(Quaternion.identity,cuff,Ease(.135f,.250f,t)*.72f);
     moving=wrist+lip*(moving-wrist);
     q=lip*q;
    }
    // At the elbow the sleeve and facing approach opposite sides of the bisector.
    if(fold>0){
     float plane=sleeve?Mathf.Min(.081f,t*.73f+.033f):seam?-.012f:-.063f;
     var offset=sleeve?Mathf.Max(0,plane-d):Mathf.Min(0,plane-d);
     if(seam)offset*=.75f;
     if(sleeve) moving+=Vector3.Lerp(normal,f,Ease(.005f,.035f,t))*(offset*fold);
     else moving+=normal*(offset*fold);
    }
    float across=Ease(-.19f,-.048f,p.x);
    var home=Vector3.LerpUnclamped(p,Panel(p),across);
    var target=Vector3.LerpUnclamped(home,moving,wrap);
    var rotation=Quaternion.SlerpUnclamped(Quaternion.SlerpUnclamped(Quaternion.identity,roll,across),q,wrap);
    positions[idx]=goals[idx]=target;turns[idx]=rotation;
   }
   // A short strain projection keeps the lining and both sides of the seam together.
   for(int k=0;k<links.Length;k++){
    ref var link=ref links[k];
    ideals[k]=(turns[link.i]*link.delta+turns[link.j]*link.delta)*.5f;
   }
   for(int pass=0;pass<6;pass++){
    for(int i=0;i<points.Length;i++)positions[i]=Vector3.LerpUnclamped(positions[i],goals[i],.028f);
    // Reuse rest directions. Only the distance error changes between iterations.
    for(int k=0;k<links.Length;k++){
     ref var link=ref links[k];int i=link.i,j=link.j;
     ref var pi=ref positions[i];ref var pj=ref positions[j];
     float x=pi.x-pj.x,y=pi.y-pj.y,z=pi.z-pj.z;
     float length=Mathf.Sqrt(x*x+y*y+z*z);
     if(length<.00001f)continue;
     float err=length-Mathf.Clamp(length,link.length*.88f,link.length*1.08f);
     float scale=.55f*err/length,inv=1/(mass[i]+mass[j]+.075f);
     ref var goal=ref ideals[k];
     x=(x*scale+(x-goal.x)*.16f)*inv;
     y=(y*scale+(y-goal.y)*.16f)*inv;
     z=(z*scale+(z-goal.z)*.16f)*inv;
     pi.x-=x*mass[i];pi.y-=y*mass[i];pi.z-=z*mass[i];
     pj.x+=x*mass[j];pj.y+=y*mass[j];pj.z+=z*mass[j];
    }
   }
   for(int i=0;i<points.Length;i++){
    var entry=points[i];if(entry.kind!='C')continue;
    float side=Ease(.145f,.22f,entry.p.x);
    float lift=Ease(1.05f,1.14f,entry.p.y);
    float drape=side*(1-lift)*Ease(.023f,.095f,entry.p.z);
    // In a relaxed pose the long front tab needs room over the lower skirt.
    float active=Mathf.Clamp01(action);
    positions[i]-=u*(drape*.029f*(1-fold)*active);
    positions[i]+=new Vector3(.017f,0,.042f)*(drape*(1-active));
    var sd=Vector3.Dot(positions[i]-e,normal);
    float tip=Ease(.212f,.266f,entry.p.x)*lift;
    float cut=Mathf.Max(0,sd+.056f);
    var slide=Vector3.Lerp(normal,u,.47f);
    positions[i]-=slide*(Mathf.Lerp(.012f*side*lift,cut,tip)*fold/Mathf.Max(.57f,Vector3.Dot(slide,normal)));
    positions[i]-=normal*(Mathf.Max(0,sd+.039f)*side*(1-lift)*fold);
    float front=Ease(-.032f,.039f,entry.p.z);
    positions[i]+=swing*Vector3.forward*(Mathf.Lerp(-.010f,.031f,front)*side*lift*fold);
    // Let the front lapel turn over the sleeve rather than crush the pinned badge.
    float turn=front*lift*Ease(.159f,.217f,entry.p.x)*fold;
    var patch=e+swing*(entry.p-elbow+new Vector3(-.015f,.004f,.049f));
    var release=patch-positions[i];
    float along=Vector3.Dot(release,normal);
    float reserve=Mathf.Max(0,-.052f-Vector3.Dot(positions[i]-e,normal));
    release-=normal*Mathf.Max(0,along-reserve);
    positions[i]+=release*(turn*.71f);
   }
   // Reconcile the two layers after the clearance step. Leave moving parts of
   // the cuff and the front of the brooch out of the rear-panel relaxation.
   for(int pass=0;pass<2;pass++){
    foreach(var link in links){
     int i=link.i,j=link.j;
     if(points[i].p.z>-.035f||points[j].p.z>-.035f)continue;
     var gap=positions[i]-positions[j];float length=gap.magnitude;
     if(length<link.length*1.04f)continue;
     var correction=gap*((length-link.length*1.04f)*.68f/(length*(mass[i]+mass[j]+.018f)));
     positions[i]-=correction*mass[i];positions[j]+=correction*mass[j];
    }
   }
   Vector3 pinPos=Vector3.zero;float total=0;int clasp=-1;
   Vector3 attach=Vector3.zero;float weight=0;
   for(int i=0;i<points.Length;i++){
    var p=points[i].p;
    float link=1-Mathf.Clamp01((p-new Vector3(.03f,1.22f,-.155f)).sqrMagnitude/.012f);
    attach+=(positions[i]-Panel(p))*link;weight+=link;
    if(points[i].kind=='R'){clasp=i;continue;}
    if(points[i].kind=='C'){
     var offset=new Vector3(.246f,1.227f,.09f)-p;
     float strength=Mathf.Clamp01(1-offset.sqrMagnitude/.0049f);
     pinPos+=(positions[i]+turns[i]*offset)*strength;total+=strength;
    }

   }
   if(clasp>=0&&total>0){
    var anchor=pinPos/total+swing*new Vector3(-.003f,0,.009f)*fold;
    var orientation=swing*Quaternion.Euler(0,14*fold,0);
    positions[clasp]=anchor;turns[clasp]=orientation;
   }
   if(weight>0)bat.position+=world.MultiplyVector(Vector3.ClampMagnitude(attach/weight,.047f));
  }
  public void Commit(){
   if(!applied)return;
   for(int i=0;i<points.Length;i++){
    points[i].target.SetPositionAndRotation(frame.MultiplyPoint3x4(positions[i]),frameTurn*turns[i]);
   }
  }
 }
}