using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace com.volcano.characterbridge {
// A temporary display skeleton. No writes to player Transforms, controllers or shared meshes.
public sealed partial class HostDance : IDisposable {
 readonly struct Basis {
  public readonly HumanBodyBones human;
  public readonly string source,driver;
  public readonly int parent;
  public readonly Vector3 position;
  public readonly Quaternion inverse,parentFrame;
  public Basis(HumanBodyBones bone,string s,string d,int p,Vector3 pos,Quaternion q,Quaternion frame){
   human=bone;source=s;driver=d;parent=p;position=pos;inverse=Quaternion.Inverse(q);parentFrame=frame;
  }
 }
 public static Profile Catalog()=>new Profile{id="Host",joints=Array.ConvertAll(axes,x=>new Joint{source=x.source,driver=x.driver})};
 public static Emote[] Moves(Profile p,IEnumerable<KeyValuePair<string,Library>> books){
  var list=Library.Merge(p,null,new Dictionary<string,ClipData>(),Array.Empty<Emote>(),books,_=>{});
  return list.Where(x=>!x.IsIdle&&x.data.bone.Length>0&&(x.props==null||x.props.Length==0)
    &&(x.data.props==null||x.data.props.Length==0)).ToArray();
 }
 sealed class Part {
  public SkinnedMeshRenderer skin;
  public Mesh mesh;
  public Transform[] original,proxy;
  public Matrix4x4[] rest;
  public bool attached;
  public void Restore(){
   if(!attached||!skin)return;
   // The equipment system may have rebound all or only some slots.
   var current=skin.bones;
   bool changed=false;
   for(int i=0;i<current.Length&&i<proxy.Length;i++)
    if(current[i]&&current[i]==proxy[i]&&proxy[i]!=original[i]){current[i]=original[i];changed=true;}
   if(changed)skin.bones=current;
   attached=false;
  }
 }
 sealed class Node {
  public Transform live,copy;
  public int index;
  public Quaternion basis;
  public Quaternion? localBind;
 }
 static int Index(string name)=>Array.FindIndex(axes,a=>name==a.source||name==a.driver);
 readonly Dictionary<Transform,int> human=new Dictionary<Transform,int>();
 readonly HashSet<Animator> seen=new HashSet<Animator>();
 void ReadAvatar(Transform owner){
  var animator=owner?owner.GetComponentInParent<Animator>():null;
  if(!animator||!seen.Add(animator)||!animator.avatar||!animator.avatar.isValid||!animator.isHuman)return;
  for(int i=0;i<axes.Length;i++){
   var bone=animator.GetBoneTransform(axes[i].human);
   if(bone)human[bone]=i;
  }
 }
 int Axis(Transform t)=>human.TryGetValue(t,out int i)?i:Index(t.name);
 Transform Pelvis(Transform bone){
  for(var t=bone;t;t=t.parent)
   if(human.TryGetValue(t,out var i)?i==0:t.name==axes[0].driver||t.name==axes[0].source)return t;
  return null;
 }
 readonly List<Part> parts=new List<Part>();
 readonly List<Node> nodes=new List<Node>();
 readonly int[] channels=new int[axes.Length];
 readonly Quaternion[] motion=new Quaternion[axes.Length];
 // In the source, the last thumb phalanx points along signed local X.
 // A host leaf has no child to align. Carry the preceding bind frame
 // through the leaf and apply flexion only, never the source's axial roll.
 readonly struct Thumb {
  public readonly int hand,a,b,c;
  public readonly Vector3 palm,first,second,tip,hinge;
  public Thumb(string side){
   hand=Index("hand_"+side);a=Index("thumb_01_"+side);b=Index("thumb_02_"+side);c=Index("thumb_03_"+side);
   palm=(axes[Index("middle_01_"+side)].position-axes[hand].position).normalized;
   first=(axes[b].position-axes[a].position).normalized;
   second=(axes[c].position-axes[b].position).normalized;
   tip=Quaternion.Inverse(axes[c].inverse)*(side=="l"?Vector3.left:Vector3.right);
   hinge=Vector3.Cross(first,second).normalized;
  }
  public bool Complete(int[] keys)=>keys[hand]>=0&&keys[a]>=0&&keys[b]>=0&&keys[c]>=0;
  public void Fit(Quaternion[] pose){
   var incoming=pose[b]*second;
   var outgoing=pose[c]*tip;
   var plane=pose[b]*hinge;
   float angle=Mathf.Atan2(Vector3.Dot(plane,Vector3.Cross(incoming,outgoing)),Vector3.Dot(incoming,outgoing))*Mathf.Rad2Deg;
   var d1=pose[a]*first;
   var d2=pose[b]*second;
   // Transport the child plane together with its parent at the edge of the pose envelope.
   var x=Vector3.RotateTowards(pose[hand]*palm,d1,72*Mathf.Deg2Rad,0);
   var shift=Quaternion.FromToRotation(d1,x);
   pose[a]=shift*pose[a];pose[b]=shift*pose[b];
   var y=Vector3.RotateTowards(x,shift*d2,58*Mathf.Deg2Rad,0);
   pose[b]=Quaternion.FromToRotation(shift*d2,y)*pose[b];
   // Soften the last portion of travel so extreme source poses retain articulation.
   float bend=angle;
   if(angle>33)bend=33+22*(1-Mathf.Exp(-(angle-33)/22));
   if(angle<0)bend=-12*(1-Mathf.Exp(angle/12));
   pose[c]=pose[b]*Quaternion.AngleAxis(bend,hinge);
  }
 }
 readonly List<Thumb> thumbs=new List<Thumb>(2);
 Transform root,display;
 Quaternion rest;
 ClipData clip;
 PairedHands contact;
 public int Mapped{get;private set;}
 public Transform Anchor=>root;
 public Renderer VisiblePart {
  get{
   foreach(var part in parts)if(part.skin&&part.skin.enabled&&part.skin.gameObject.activeInHierarchy&&
    part.skin.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)return part.skin;
   return null;
  }
 }
 HostDance(){}
 public static HostDance Attach(IEnumerable<SkinnedMeshRenderer> skins,ClipData data){
  var dance=new HostDance();
  try{
   if(dance.Bind(skins,data))return dance;
   dance.Dispose();return null;
  }catch{dance.Dispose();throw;}
 }
 bool Bind(IEnumerable<SkinnedMeshRenderer> skins,ClipData data){
  if(data==null||data.frames<2||data.duration<=0||data.bone.Length==0)return false;
  clip=data;
  for(int i=0;i<axes.Length;i++)channels[i]=Array.IndexOf(data.bone,axes[i].source);
  var groups=new Dictionary<Transform,List<Part>>();
  foreach(var s in skins.Distinct()){
   if(!s||!s.gameObject.activeInHierarchy||!s.sharedMesh)continue;
   var bones=s.bones;
   if(bones.Length==0)continue;
   ReadAvatar(s.transform);ReadAvatar(s.rootBone?s.rootBone:bones[0]);
   var anchor=bones.Select(Pelvis).FirstOrDefault(t=>t);
   if(!anchor)continue;
   var binds=s.sharedMesh.bindposes;
   if(binds.Length!=bones.Length)continue;
   if(!groups.TryGetValue(anchor,out var group))groups.Add(anchor,group=new List<Part>());
   group.Add(new Part{skin=s,original=bones,mesh=s.sharedMesh,rest=binds});
  }
  foreach(var group in groups.OrderByDescending(g=>g.Value.Count(p=>p.skin.enabled&&!p.skin.forceRenderingOff))){
   if(!group.Value.Any(p=>p.skin.enabled&&!p.skin.forceRenderingOff))continue;
   if(!Prepare(group.Key,group.Value)){if(display)return false;continue;}
   foreach(var p in parts){p.attached=true;p.skin.bones=p.proxy;}
   return true;
  }
  return false;
 }
 bool Prepare(Transform anchor,List<Part> items){
  var frames=new Dictionary<Transform,Matrix4x4>();
  var mapped=new Dictionary<int,Transform>();
  // Join the part-local bind spaces at shared joints, including separately exported heads.
  var pending=items.OrderByDescending(p=>p.original.Count(t=>t&&Axis(t)>=0)).ToList();
  while(pending.Count>0){
   var p=pending.FirstOrDefault(x=>frames.Count==0||x.original.Any(t=>t&&frames.ContainsKey(t)));
   if(p==null)break;
   pending.Remove(p);
   var toRoot=Matrix4x4.identity;
   for(int i=0;i<p.original.Length;i++)if(p.original[i]&&frames.TryGetValue(p.original[i],out var shared)){
    toRoot=shared*p.rest[i];break;
   }
   for(int i=0;i<p.original.Length;i++){
    var t=p.original[i];
    if(!t||!t.IsChildOf(anchor)||frames.ContainsKey(t))continue;
    frames.Add(t,toRoot*p.rest[i].inverse);
    int j=Axis(t);
    if(j>=0)mapped[j]=t;
   }
  }
  Transform Joint(string name)=>mapped.TryGetValue(Index(name),out var value)?value:null;
  Vector3 Position(string name)=>frames[Joint(name)].GetColumn(3);
  foreach(var name in new[]{"pelvis","spine_01","head","upperarm_l","upperarm_r","lowerarm_l","lowerarm_r",
                            "hand_l","hand_r","thigh_l","thigh_r","calf_l","calf_r","foot_l","foot_r"})
   if(!Joint(name))return false;
  if(!mapped.Keys.Any(i=>channels[i]>=0))return false;
  var up=Position("head")-Position("pelvis");
  var right=Position("upperarm_r")-Position("upperarm_l");
  if(up.sqrMagnitude<1e-8f||Vector3.Cross(right.normalized,up.normalized).sqrMagnitude<.5f)return false;
  // Pick the dominant up axis so a forward head tilt does not tilt the entire skeleton.
  var vertical=new[]{Vector3.up,Vector3.down,Vector3.forward,Vector3.back,Vector3.left,Vector3.right}
   .OrderByDescending(v=>Vector3.Dot(v,up)).First();
  var upright=Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(right,vertical),vertical));
  root=anchor;rest=upright*frames[root].rotation;Mapped=mapped.Count;
  foreach(string side in new[]{"l","r"}){
   var t=new Thumb(side);
   if(t.Complete(channels)&&mapped.ContainsKey(t.a)&&mapped.ContainsKey(t.b)&&mapped.ContainsKey(t.c)
      &&mapped[t.c].parent==mapped[t.b]&&mapped[t.b].parent==mapped[t.a])thumbs.Add(t);
  }
  var proxies=new Dictionary<Transform,Transform>();
  Transform Copy(Transform t){
   if(!t||!t.IsChildOf(root))return t;
   if(proxies.TryGetValue(t,out var found))return found;
   Transform parent=t==root?null:Copy(t.parent);
   var dst=new GameObject("CB Display "+t.name){hideFlags=HideFlags.HideAndDontSave}.transform;
   if(!parent)display=dst;
   else dst.SetParent(parent,false);
   proxies[t]=dst;
   var n=new Node{live=t,copy=dst,index=-1};
   nodes.Add(n);
   if(frames.TryGetValue(t,out var m)){
    int j=Axis(t);
    if(j>=0&&mapped[j]==t){
     n.index=j;
     // Align the principal segment in rest space before applying the animated delta.
     int child=Array.FindIndex(axes,a=>a.parent==j);
     if(t==root||axes[j].source.StartsWith("spine_"))child=-1;
     if(axes[j].source.StartsWith("hand_"))child=Index("middle_01_"+axes[j].source.Substring(5));
     var align=Quaternion.identity;
     if(child>=0&&mapped.TryGetValue(child,out var tip)){
      Vector3 from=upright*((Vector3)frames[tip].GetColumn(3)-(Vector3)m.GetColumn(3));
      Vector3 to=axes[child].position-axes[j].position;
      if(from.sqrMagnitude>1e-10f&&to.sqrMagnitude>1e-10f)align=Quaternion.FromToRotation(from,to);
     }
     n.basis=align*upright*m.rotation;
     foreach(var thumb in thumbs)if(thumb.c==j){
      var previous=frames[mapped[thumb.b]];
      var segment=upright*((Vector3)m.GetColumn(3)-(Vector3)previous.GetColumn(3));
      if(segment.sqrMagnitude>1e-10f)n.basis=Quaternion.FromToRotation(segment,thumb.second)*upright*m.rotation;
     }
    }else if(t.parent&&frames.TryGetValue(t.parent,out var par)&&t.name.StartsWith("Base Human",StringComparison.Ordinal))
     n.localBind=Quaternion.Inverse(par.rotation)*m.rotation;
   }
   return dst;
  }
  foreach(var item in items){
   item.proxy=Array.ConvertAll(item.original,Copy);
   parts.Add(item);item.rest=null;
  }
  if(clip.pairedHands){
   var map=new Dictionary<string,Transform>();
   foreach(var n in nodes)if(n.index>=0)map[axes[n.index].source]=n.copy;
   contact=PairedHands.Bind(clip,map);
  }
  return Sample(0,null);
 }
 public bool Sample(double elapsed,float? heading){
  if(!root||!display||!root.gameObject.activeInHierarchy)return false;
  foreach(var part in parts)if(!part.skin||part.skin.sharedMesh!=part.mesh)return false;
  double time=Math.Max(0,elapsed);
  double phase=clip.plan!=null?clip.plan.Motion(time):clip.period>0?(time%clip.period)/clip.period*clip.duration:time%clip.duration;
  float frame=Mathf.Clamp01((float)(phase/clip.duration))*(clip.frames-1);
  int a=Math.Min((int)frame,clip.frames-2);
  float u=frame-a,mix=Mathf.SmoothStep(0,1,(float)time*5);
  var forward=root.rotation*Quaternion.Inverse(rest)*Vector3.forward;
  var yaw=Quaternion.Euler(0,heading??Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,0);
  for(int i=0;i<axes.Length;i++){
   var axis=axes[i];
   var parent=axis.parent<0?yaw:motion[axis.parent];
   int k=channels[i];
   if(k<0){motion[i]=parent;continue;}
   var q=clip.rotations[k];
   motion[i]=parent*axis.parentFrame*Quaternion.Lerp(q[a],q[a+1],u)*axis.inverse;
  }
  foreach(var thumb in thumbs)thumb.Fit(motion);
  display.position=root.position;
  if(clip.travel!=null)display.position+=yaw*Vector3.Lerp(clip.travel[a],clip.travel[a+1],u)*mix;
  display.localScale=root.lossyScale;
  foreach(var n in nodes){
   if(!n.live||!n.copy)return false;
   if(n.live!=root){
    n.copy.localPosition=n.live.localPosition;
    n.copy.localScale=n.live.localScale;
   }
   if(n.index>=0&&channels[n.index]>=0)
    n.copy.rotation=Quaternion.Slerp(n.live.rotation,motion[n.index]*n.basis,mix);
   else if(n.live==root)n.copy.rotation=n.live.rotation;
   else n.copy.localRotation=Quaternion.Slerp(n.live.localRotation,n.localBind??n.live.localRotation,mix);
  }
  contact?.Apply((float)phase,mix);
  return true;
 }
 public void Dispose(){
  foreach(var part in parts)try{part.Restore();}catch(Exception ex){Debug.LogException(ex);}
  parts.Clear();nodes.Clear();seen.Clear();human.Clear();root=null;
  if(display){
   if(Application.isPlaying)Object.Destroy(display.gameObject);else Object.DestroyImmediate(display.gameObject);
   display=null;
  }
 }
}
}
