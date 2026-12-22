using System.Collections.Generic;
using UnityEngine;
namespace CharacterBridge {
internal sealed class LuxBelt {
 readonly LuxierModule settings;
 readonly Transform hip,thigh,knee;
 readonly Transform[] trim=new Transform[2];
 readonly Matrix4x4[] trimBind=new Matrix4x4[2];
 readonly Vector3[] near=new Vector3[2],far=new Vector3[2];
 readonly Matrix4x4 bind;
 readonly Transform[] joints=new Transform[31];
 readonly Vector3[] local=new Vector3[31];
 readonly Quaternion[] rotation=new Quaternion[31];
 readonly Vector3[] correction=new Vector3[31];
 readonly Vector3[] outward=new Vector3[6];
 readonly Vector3[] chain=new Vector3[7];
 readonly Vector3[] target=new Vector3[31];
 Vector3 previous,velocity,pendulum,speed;
 bool applied,ready;
 // Each column is an attachment strip, not a separate pendant. The two end
 // columns terminate at the belt loops. The fish hangs from a separate pivot.
 public LuxBelt(LuxierModule cfg,SkinnedMeshRenderer skin,Dictionary<string,Transform> map){
  settings=cfg;hip=map["pelvis"];thigh=map["thigh_r"];knee=map["calf_r"];
  var bones=skin.bones;var binds=skin.sharedMesh.bindposes;
  bind=binds[System.Array.IndexOf(bones,hip)];
  for(int i=0;i<2;i++){
   trim[i]=map[i==0?"pmx_b120":"pmx_b121"];
   trimBind[i]=binds[System.Array.IndexOf(bones,trim[i])];
  }
  for(int i=0;i<31;i++)joints[i]=map["pmx_b"+(i==30?290:248+i)];
  outward[0]=new Vector3(.21f,0,-.98f);
  outward[1]=new Vector3(.76f,0,-.65f);
  outward[2]=new Vector3(.99f,0,.105f);
  outward[3]=new Vector3(.72f,0,.694f);
  outward[4]=new Vector3(.33f,0,.944f);
  outward[5]=new Vector3(.08f,0,.997f);
 }
 public void Clear(){
  if(!applied)return;
  for(int i=0;i<31;i++)if(joints[i]){
   joints[i].localPosition=local[i];joints[i].localRotation=rotation[i];
  }
  applied=false;
 }
 public void Reset(){Clear();ready=false;pendulum=speed=velocity=Vector3.zero;System.Array.Clear(correction,0,31);}
 static float Smooth(float lo,float hi,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(lo,hi,v));
 // The outer links must also clear a glove passing beside the hip. Keep
 // these samples in torso bind space, just like the arm pressure probes.
 public void Frame(Matrix4x4 to){
  for(int i=0;i<chain.Length;i++)chain[i]=to.MultiplyPoint3x4(chain[i]);
 }
 public void Guard(Vector3 p,float r,ref Vector3 correction){
  if((p-chain[2]).sqrMagnitude>.040f)return;
  for(int k=0;k<chain.Length;k++){
   var d=p-chain[k];
   float radius=r+(k==6?.031f:.0225f);
   if(d.sqrMagnitude>=radius*radius)continue;
   var n=new Vector3(.82f,0,.57f);
   if(k==6)n=new Vector3(1,0,-.21f);
   else if(k<2)n=new Vector3(.42f,0,.9f);
   float len=d.magnitude;
   var normal=(n*.8f+d/Mathf.Max(.003f,len)*.66f).normalized;
   correction+=normal*Mathf.Max(0,radius-len-Vector3.Dot(normal,correction));
  }
 }
 public void Solve(float dt,bool reset){
  var from=hip.localToWorldMatrix*bind;var to=from.inverse;
  var pos=from.MultiplyPoint3x4(new Vector3(.128f,.90f,0));
  if(reset||!ready||Vector3.Distance(previous,pos)>.3f){Reset();previous=pos;ready=true;reset=true;}
  if(dt>.00001f){
   var move=to.MultiplyVector(pos-previous)/dt;
   var impulse=Vector3.ClampMagnitude(move-velocity,.65f);
   previous=pos;velocity=move;
   speed-=impulse*.255f;
   // Closed form of a damped second-order system. Avoid frame-rate dependent drag.
   const float decay=14,omega=20;
   float e=Mathf.Exp(-decay*dt),s=Mathf.Sin(dt*omega)/omega,c=Mathf.Cos(dt*omega);
   var next=e*((c+decay*s)*pendulum+s*speed);
   speed=e*((c-decay*s)*speed-(decay*decay+omega*omega)*s*pendulum);
   pendulum=Vector3.ClampMagnitude(next,.013f);
  }
  // Fit two short capsules to the moving trim on the outer thigh.
  for(int j=0;j<2;j++){
   var m=to*trim[j].localToWorldMatrix*trimBind[j];
   var a=j==0?new Vector3(.154f,.782f,.012f):new Vector3(.159f,.782f,-.010f);
   near[j]=m.MultiplyPoint3x4(a);far[j]=m.MultiplyPoint3x4(a-.046f*Vector3.up);
  }
  var start=to.MultiplyPoint3x4(thigh.position);
  var axis=to.MultiplyPoint3x4(knee.position)-start;
  float length=axis.magnitude;axis/=Mathf.Max(.001f,length);
  var swing=pendulum*settings.bounce;
  for(int i=0;i<31;i++){
   Transform joint=joints[i];
   local[i]=joint.localPosition;rotation[i]=joint.localRotation;
   var point=to.MultiplyPoint3x4(joint.position);
   bool fish=i==30;
   int column=i%6,row=i/6;
   Vector3 normal=fish?new Vector3(.95f,0,-.31f):outward[column];
   float free=fish?1:(column==0||column==5?.30f:1)*Smooth(0,2.26f,row+.32f);
   // Test the visible weight centre rather than the pivot inside the belt.
   var sample=point+(fish?new Vector3(.015f,-.028f,.003f):normal*.004f);
   float along=Mathf.Clamp(Vector3.Dot(sample-start,axis),0,length);
   var sep=sample-start-axis*along;
   float lift=Smooth(.015f,.94f,axis.z);
   float front=Mathf.Clamp01(normal.z+.28f);
   var outDir=(normal+Vector3.up*(lift*front*1.15f)).normalized;
   float minGap=fish?.013f:Mathf.Lerp(.0055f,.012f,Smooth(0,2,row));
   float depth=Mathf.Max(0,(fish?.095f:.092f)-sep.magnitude);
   float flank=column==3?1:column==2?.76f:.24f;
   float extra=fish?0:flank*(.0035f+.009f*lift);
   float travel=Mathf.Clamp(minGap+depth*.89f+lift*front*.008f+extra,.003f,fish?.025f:.048f);
   // When the leg folds against the torso, slide the links towards the
   // outside of the hip instead of driving them up through the belt pouch.
   if(!fish){
    outDir.x+=flank*lift*.36f;
    outDir.y=Mathf.Min(outDir.y,.48f);
    outDir=outDir.normalized;
   }
   var contact=free*settings.clearance*travel*outDir;
   if(!fish&&column==3)contact.z+=free*.003f*settings.clearance;
   if(!fish){
    contact.x+=free*settings.clearance*flank*Smooth(.47f,.90f,lift)*.006f;
    contact.y+=free*settings.clearance*front*Smooth(.66f,1,lift)*.006f;
   }
   if(!fish&&column>=2&&column<=4)
    contact.z+=free*settings.clearance*flank*(.005f+.006f*lift);
   if(!fish&&(column==2||column==3)&&row>0&&lift>.01f){
    Vector3 trimMove=Vector3.zero;
    for(int j=0;j<2;j++){
     Vector3 line=far[j]-near[j];
     var p=sample+contact-near[j];
     var diff=p-line*Mathf.Clamp01(Vector3.Dot(p,line)/Mathf.Max(.000001f,line.sqrMagnitude));
     float missing=.032f-diff.magnitude;
     if(missing<=0)continue;
     // The near side of this trim passes up in front of the chain. Route
     // the charm around it without pushing the fixed belt loop into the leg.
     var dir=(diff+new Vector3(.012f,.013f,-.010f)).normalized;
     trimMove+=dir*Mathf.Max(0,missing-Vector3.Dot(dir,trimMove));
    }
    contact+=Vector3.ClampMagnitude(trimMove,.018f)*settings.clearance*lift*free;
   }
   var old=correction[i];
   float follow=reset?1:dt==0?0:1-Mathf.Exp(-dt*(contact.sqrMagnitude>old.sqrMagnitude?78:26));
   var value=Vector3.Lerp(old,contact,follow);
   correction[i]=value;
   var lateral=Vector3.ProjectOnPlane(swing,normal);
   target[i]=point+value+free*(lateral+normal*Mathf.Max(0,Vector3.Dot(swing,normal)));
  }
  // Both rows of the narrow cord describe the same cross-section at the
  // clasp. Solve one displacement over the whole width to avoid a kink
  // under a high knee. Its inboard end stays at the original belt hole.
  var clasp=Vector3.Lerp(correction[10],correction[16],.42f);
  clasp.x*=.45f;
  clasp.y=Mathf.Min(.011f,clasp.y);
  clasp.z=Mathf.Min(.033f,clasp.z);
  for(int row=0;row<3;row++){
   int col=4+row*6;
   target[col]=to.MultiplyPoint3x4(joints[col].position)+clasp;
   target[col+1]=to.MultiplyPoint3x4(joints[col+1].position)-clasp*.246f;
  }
  for(int i=0;i<31;i++)joints[i].position=from.MultiplyPoint3x4(target[i]);
  chain[0]=from.MultiplyPoint3x4(target[10]+new Vector3(.003f,-.010f,0));
  chain[1]=from.MultiplyPoint3x4((target[15]+target[16])*.5f);
  chain[2]=from.MultiplyPoint3x4(target[15]);
  chain[3]=from.MultiplyPoint3x4(target[21]);
  chain[4]=from.MultiplyPoint3x4((target[15]+target[14])*.5f);
  chain[5]=from.MultiplyPoint3x4(target[20]+new Vector3(.014f,0,.009f));
  chain[6]=from.MultiplyPoint3x4(target[30]+new Vector3(.018f,-.029f,.005f));
  applied=true;
 }
}
}
