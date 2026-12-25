using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Perlica only. All probes are in bind metres and affect the display rig only.
public sealed class PerlicaCoat {
 sealed class Link {
  public Transform t;
  public Matrix4x4 bind;
  public Vector3 before;
  public Vector3 Point(Vector3 p)=>t.TransformPoint(bind.MultiplyPoint3x4(p));
  public void Save()=>before=t.localPosition;
  internal void Restore(){if(t)t.localPosition=before;}
  public void Separate(Vector3 probe,Vector3 wall,Vector3 n,float limit){
   var penetration=Vector3.Dot(wall-Point(probe),n);
   if(penetration>0)t.position+=n*Mathf.Min(limit,penetration);
  }
 }
 sealed class Strip {
  public Link top,mid,end,skirt,neighbor;
  public Vector3 seam,waist,hem,axis;
  public float blend;
  public Vector3 Fold(Vector3 point)=>Vector3.Lerp(skirt.Point(point),neighbor.Point(point),blend);
 }
 sealed class Shoulder {
  public Link collar,hood,arm,elbow,wrist,twist,rear;
  public Quaternion originalTwist;
  public bool twisted;
  public Quaternion before;
  public bool adjusted;
  public int sign,shape,opening;
 }
 // The shoulder and lining share seam positions. Apply the same smooth
 // correction to both sides of each UV split, once per loaded character pack.
 // Return an owned mesh so the original asset and its facial shapes stay intact.
 public static Mesh Tailor(Mesh source){
  if(!source || !source.isReadable || source.vertexCount!=25718 || source.GetIndexCount(0)!=76665)return null;
  Vector3[] v=source.vertices;
#if CB_IL2CPP
  var empty=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(0);
#else
  Vector3[] empty=null;
#endif
  var mesh=UnityEngine.Object.Instantiate(source);
  try{
   mesh.name=source.name;
   foreach(int sign in new[]{-1,1}){
    var delta=new Vector3[v.Length];
    for(int i=0;i<v.Length;i++){
     var a=v[i];float x=a.x*sign;
     if(x<.097f||x>.205f||a.y<1.245f||a.y>1.395f||a.z<-.125f||a.z>.018f)continue;
     float Fade(float start,float end,float f)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,f));
     float w=Fade(.097f,.142f,x)*Fade(.205f,.158f,x)*Fade(1.245f,1.278f,a.y)*Fade(1.395f,1.32f,a.y)
      *Fade(-.125f,-.088f,a.z)*Fade(.018f,-.022f,a.z);
     delta[i]=(new Vector3(.121f*sign,1.361f,-.056f)-a)*(.56f*w);
    }
    mesh.AddBlendShapeFrame(sign<0?"CB_Shoulder_L":"CB_Shoulder_R",100,delta,empty,empty);
   }
   // Arm skin and trim share the atlas. Split by connected triangles so
   // only lapels, lining and sleeve roots receive the extra morphs.
   var tri=source.GetTriangles(0);
   // Only use the island map with the audited display topology. Unknown
   // revisions retain the two original shoulder shapes and legacy solver.
   uint hash=2166136261u;
   foreach(var index in tri)hash=unchecked((hash^(uint)index)*16777619u);
   if(hash!=0x30C4ABC0u)return mesh;
   var parent=new int[v.Length];
   for(int j=0;j<parent.Length;j++)parent[j]=j;
   int Root(int j){while(parent[j]!=j){parent[j]=parent[parent[j]];j=parent[j];}return j;}
   for(int j=0;j<tri.Length;j+=3){
    int root=Root(tri[j]);
    parent[Root(tri[j+1])]=root;parent[Root(tri[j+2])]=root;
   }
   var count=new int[v.Length];
   for(int j=0;j<tri.Length;j+=3)count[Root(tri[j])]++;
   foreach(int sign in new[]{-1,1}){
    var delta=new Vector3[v.Length];
    for(int i=0;i<v.Length;i++){
     int n=count[Root(i)];
     if(n!=967&&n!=575&&n!=1250&&n!=1100&&n!=400&&n!=1255&&n!=1304)continue;
     var p=v[i];float x=p.x*sign;
     float Fade(float start,float end,float f)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,f));
     // Ease the sleeve cap under the lapel without reducing forearm volume.
     if(n==1255||n==1304){
      var axis=new Vector3(.753f*sign,-.658f,-.029f);
      var r=p-new Vector3(.13037f*sign,1.35545f,-.0582f);
      float dist=Vector3.Dot(r,axis);
      float keep=Fade(.177f,.087f,dist)*Fade(.02f,.09f,x);
      delta[i]=-(r-dist*axis)*(.32f*keep);
      continue;
     }
     // The lining slides out along the upper arm, with a separate
     // allowance for the front fold. Use the same field across UV seams.
     float w=Fade(.075f,.137f,x)*Fade(.193f,.15f,x)*Fade(1.226f,1.329f,p.y)
      *Fade(-.161f,-.098f,p.z)*Fade(.072f,.015f,p.z);
     float front=Fade(-.049f,-.01f,p.z);
     delta[i]=new Vector3(.034f*sign,-.013f,.003f*front)*w + new Vector3(.003f*sign,-.003f,.017f)*front*Fade(.092f,.149f,x)*Fade(.225f,.164f,x)*Fade(1.246f,1.315f,p.y)*Fade(.075f,.023f,p.z);
     float under=Fade(.092f,.147f,x)*Fade(.19f,.154f,x)*Fade(1.185f,1.252f,p.y)*Fade(1.318f,1.266f,p.y);
     delta[i]+=new Vector3(.024f*sign,-.008f,0)*under;
    }
    mesh.AddBlendShapeFrame(sign<0?"CB_Collar_L":"CB_Collar_R",100,delta,empty,empty);
   }
   return mesh;
  }catch{
   if(Application.isPlaying)UnityEngine.Object.Destroy(mesh);else UnityEngine.Object.DestroyImmediate(mesh);
   throw;
  }
 }
 readonly SkinnedMeshRenderer skin;
 readonly Link pelvis,chest;
 readonly Strip[] strips;
 readonly Shoulder[] shoulders;
 readonly Link[] offsets;
 readonly float scale;
 bool applied;
 internal static PerlicaCoat Create(Rig rig,Dictionary<string,Transform> bones){
  try{return new PerlicaCoat(rig,bones);}
  catch(KeyNotFoundException){return null;}
 }
 PerlicaCoat(Rig rig,Dictionary<string,Transform> map){
  skin=rig.Skin;
  var joints=rig.Skin.bones;var bind=rig.Skin.sharedMesh.bindposes;scale=rig.P.scale;
  var list=new List<Link>();
  Link Get(string name,bool move=false){
   var t=map[name];int index=Array.IndexOf(joints,t);
   if(index<0||index>=bind.Length)throw new KeyNotFoundException(name);
   var link=new Link{t=t,bind=bind[index]};
   if(move)list.Add(link);
   return link;
  }
  pelvis=Get("pelvis");chest=Get("spine_05");
  var ring=new List<Strip>();var pair=new List<Shoulder>();
  Link Panel(string name)=>Get(map["dyn_Cloth_volume_"+name].GetChild(0).name);
  var front=Panel("fn");var back=Panel("bk");
  void Add(string prefix,string suffix,Link a,Link b,float blend,Vector3 axis,Vector3 waist,Vector3 seam,Vector3 hem){
   ring.Add(new Strip{top=Get(prefix+"01"+suffix,true),mid=Get(prefix+"02"+suffix,true),
    end=Get(prefix+"03"+suffix,true),axis=axis.normalized,skirt=a,neighbor=b,blend=blend,
    waist=waist,seam=seam,hem=hem});
  }
  foreach(string side in new[]{"l","r"}){
   int s=side=="l"?-1:1;string u=side.ToUpperInvariant();
   var a=Panel(side+"_A");var b=Panel(side+"_B");var c=Panel(side+"_C");
   Vector3 V(float x,float y,float z)=>new Vector3(x*s,y,z);
   Add("dyn_coat_fr_","_"+u,front,a,.63f,V(.55f,0,.84f),V(.092f,1.126f,.109f),V(.104f,1.024f,.119f),V(.119f,.921f,.119f));
   Add("dyn_coat_","_f"+u,a,b,.42f,V(.83f,0,.56f),V(.135f,1.14f,.046f),V(.15f,1.036f,.072f),V(.174f,.933f,.071f));
   Add("dyn_coat_","_"+u,b,c,.11f,V(1,0,-.13f),V(.155f,1.137f,-.044f),V(.178f,1.033f,-.05f),V(.197f,.947f,-.045f));
   Add("dyn_coat_mid_","_"+u,c,b,.13f,V(.57f,0,-.82f),V(.102f,1.145f,-.128f),V(.124f,1.052f,-.143f),V(.136f,.984f,-.151f));
   pair.Add(new Shoulder{sign=s,rear=Get("dyn_coat_mid_01_"+u),twist=map.ContainsKey("upperarm_twist_01_"+side)?Get("upperarm_twist_01_"+side):null,shape=skin.sharedMesh.GetBlendShapeIndex("CB_Shoulder_"+u),opening=skin.sharedMesh.GetBlendShapeIndex("CB_Collar_"+u),arm=Get("upperarm_"+side),wrist=Get("hand_"+side),elbow=Get("lowerarm_"+side),collar=Get("dyn_coat_collar_01_f"+u,true),hood=Get("dyn_coat_mid_01_hat_"+u,true)});
  }
  Add("dyn_coat_bk_","",back,back,0,Vector3.back,new Vector3(0,1.15f,-.154f),new Vector3(0,1.056f,-.173f),new Vector3(0,.99f,-.188f));
  strips=ring.ToArray();shoulders=pair.ToArray();offsets=list.ToArray();
 }
 public void Restore(){
  if(!applied)return;
  foreach(var t in offsets)t.Restore();
  foreach(var s in shoulders)if(s.adjusted&&s.arm.t)s.arm.t.localRotation=s.before;
  foreach(var s in shoulders)if(s.twisted&&s.twist.t){s.twist.t.localRotation=s.originalTwist;s.twisted=false;}
  if(skin)foreach(var s in shoulders){
   if(s.shape>=0)skin.SetBlendShapeWeight(s.shape,0);
   if(s.opening>=0)skin.SetBlendShapeWeight(s.opening,0);
  }
  applied=false;
 }
 // Intersect the forearm with the waist and the flared edge. Keep the
 // adjustment on the emote clone and preserve the elbow and wrist angles.
 void ClearSleeve(Shoulder s,Quaternion hipAxes,float weight){
  if(weight<=0)return;
  var up=hipAxes*Vector3.up;
  var center=pelvis.Point(new Vector3(0,1,-.024f));
  var root=s.arm.t.position;
  var elbow=s.elbow.t.position;
  var wrist=s.wrist.t.position;
  Vector3 push=Vector3.zero,axis=Vector3.zero;
  float best=0,total=0;
  for(int j=0;j<=4;j++){
   var point=Vector3.Lerp(elbow,wrist,.25f*j);
   var v=(point-center)/scale;
   float h=Vector3.Dot(v,up);
   if(h>.20f||h<-.16f)continue;
   Vector3 radial=v-up*h;
   float r=radial.magnitude;
   if(r>.45f||r<.001f)continue;
   var n=radial/r;
   float limit=.132f;
   foreach(var panel in strips){
    if(Vector3.Dot(n,hipAxes*panel.axis)<0)continue;
    var end=(panel.end.Point(panel.hem)-center)/scale;
    var seam=(panel.mid.Point(panel.seam)-center)/scale;
    float t=Mathf.InverseLerp(Vector3.Dot(end,up)-.012f,Mathf.Max(Vector3.Dot(seam,up),Vector3.Dot(end,up)+.05f),h);
    limit=Mathf.Max(limit,Vector3.Dot(n,Vector3.Lerp(end,seam,t)));
   }
   float fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.16f,-.04f,h))*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.20f,.085f,h));
   var d=point-root;
   float depth=(limit+.058f-r)*fade*scale*Mathf.Clamp01(r/.055f);
   if(depth>0){
    // Blend neighbours so switching the deepest sample cannot snap the pose.
    float influence=depth*depth;
    best=Mathf.Max(best,depth);total+=influence;
    push+=n*influence;axis+=d*influence;
   }
  }
  if(total>1e-10f){
   axis/=total;push*=best/total;
   var q=Quaternion.FromToRotation(axis,axis+push);
   s.adjusted=true;s.before=s.arm.t.localRotation;
   s.arm.t.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.RotateTowards(Quaternion.identity,q,13),weight)*s.arm.t.rotation;
  }
 }
 internal void Fit(Quaternion hipAxes,float dance){
  foreach(var t in offsets)t.Save();
  applied=true;
  var up=hipAxes*Vector3.up;
  foreach(var s in strips){
   var normal=hipAxes*s.axis;
   // The upper anchor follows the lower ribs. The waist is shared between
   // torso and pelvis; folding in half should not stretch the chest seam.
   var waist=Vector3.Lerp(chest.Point(s.waist),pelvis.Point(s.waist),.62f);
   s.top.Separate(s.waist,waist+normal*.009f*scale,normal,.026f*scale);
   s.mid.Separate(s.seam,pelvis.Point(s.seam)+normal*.010f*scale,normal,.064f*scale);
   // Project against the sloped panel, including the part below the last joint.
   Vector3 wall=s.Fold(s.hem);
   Vector3 slope=wall-s.Fold(s.hem+Vector3.up*.10f);
   Vector3 n=Vector3.ProjectOnPlane(normal,slope).normalized;
   n=Vector3.RotateTowards(normal,n,1.37f,0);
   float rise=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.85f,Vector3.Dot(n,up)));
   s.mid.t.position+=up*(.014f*rise*scale);
   s.end.Separate(s.hem,wall+n*((.018f+.016f*rise)*scale),n,.125f*scale);
  }
  var axes=chest.t.rotation*chest.bind.rotation;
  foreach(var s in shoulders){
   var outward=axes*Vector3.right*s.sign;
   var forward=axes*Vector3.forward;
   s.adjusted=false;
   ClearSleeve(s,hipAxes,dance);
   var arm=s.arm.t.position;
   Vector3 edge=new Vector3(.135f*s.sign,1.317f,.028f);
   Vector3 facing=(forward+.38f*outward).normalized;
   s.collar.Separate(edge,chest.Point(edge)+facing*.012f*scale,facing,.04f*scale);
   var shoulder=new Vector3(.149f*s.sign,1.353f,-.004f);
   s.collar.Separate(shoulder,arm+forward*(.064f*scale),forward,.037f*scale);
   float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.62f,.60f,Vector3.Dot((s.elbow.t.position-arm).normalized,axes*Vector3.up)));
   // Blend with the existing clip entry/exit weight. No accumulating
   // per-frame offsets, no extra retargeting on host bones.
   float across=Vector3.Dot((s.elbow.t.position-arm).normalized,forward);
   float drive=Mathf.Max(lift,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.88f,Mathf.Abs(across))));
   float slide=s.opening>=0?Mathf.Clamp01(dance)*Mathf.Lerp(.56f,1,drive):0;
   if(slide>0 && s.twist!=null && s.twist.t.parent==s.arm.t){
    // Unroll only the display helper. Projecting the chest forward onto
    // the section normal to the upper arm fades the torque at the pole.
    var axis=(s.elbow.t.position-arm).normalized;
    var radial=s.twist.t.rotation*(s.twist.bind.rotation*Vector3.forward);
    var torque=Vector3.Dot(axis,Vector3.Cross(radial,forward));
    s.originalTwist=s.twist.t.localRotation;s.twisted=true;
    // Ease off near full lateral extension.
    // Rolling the stretched shoulder can drive its inner seam into the bodice.
    float roll=.46f+.54f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.995f,.67f,Vector3.Dot(axis,outward)));
    s.twist.t.rotation=Quaternion.AngleAxis(52f*torque*slide*roll,axis)*s.twist.t.rotation;
   }
   if(s.shape>=0)skin.SetBlendShapeWeight(s.shape,lift*(1-slide)*100);
   if(s.opening>=0)skin.SetBlendShapeWeight(s.opening,slide*100);
   s.collar.t.position+=(forward*.025f+outward*.021f)*(scale*lift);
   s.collar.t.position+=(forward*.061f+outward*.031f)*(scale*slide*lift);
   // The rear link is already saved in offsets as the top of the back strip.
   s.rear.t.position-=(forward*.040f+axes*Vector3.up*.025f)*(scale*slide*drive);
   var hood=new Vector3(.118f*s.sign,1.274f,-.142f);
   s.hood.Separate(hood,chest.Point(hood)-forward*(.008f*scale),-forward,.038f*scale);
  }
 }
}
}
