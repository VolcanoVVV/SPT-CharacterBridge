using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace com.volcano.characterbridge {
// All distances are measured in neutral model space. A live pose must not
// turn a crouch, shoulder roll or leg lift into a change of clothing size.
public sealed class WearableFit:IDisposable {
 public enum Region { Auto,Torso,Waist,Head,Eyes,Arm,Leg,OuterTorso,Helmet,Headset,Mask,Armor,Vest }
 sealed class JointPair {
  public Transform source,target;
  public Matrix4x4 host,avatar;
  public Vector3 a=>host.GetColumn(3);
  public Vector3 b;
  public Region zone;
 }
 readonly Dictionary<Transform,JointPair> joints=new Dictionary<Transform,JointPair>();
 readonly Dictionary<string,JointPair> names=new Dictionary<string,JointPair>();
 readonly Dictionary<(Transform,Region),Transform> sockets=new Dictionary<(Transform,Region),Transform>();
 readonly List<Transform> created=new List<Transform>();
 readonly Rig rig;
 public readonly EquipmentProfile Profile;
 public readonly FitValues Settings;
 public readonly bool Detailed;
 public readonly int Revision;
 public readonly int Detail;
 readonly Dictionary<(Transform,Region),Matrix4x4> neutral=new Dictionary<(Transform,Region),Matrix4x4>();
 internal Matrix4x4 BindMap(Transform anchor,Region region){
  Socket(anchor,region);
  return neutral.TryGetValue((anchor,region),out var m)?m:Matrix4x4.zero;
 }
 public static bool Garment(Region r)=>r==Region.Armor||r==Region.Vest||r==Region.OuterTorso;
 readonly float scale;
 readonly Vector3 pelvis,hip,shoulders,chest,eye;
 readonly float rise;
 public readonly Vector3 Torso,Waist,Head,Arm,Leg;
 public readonly float Overall;
 public readonly Vector3 Adjustment;
 public readonly bool Ready;
 static float Ratio(float size,float reference,float fallback=1){
  float ratio=reference>.01f?size/reference:0;
  return ratio>.25f&&ratio<2?Mathf.Clamp(ratio,.60f,1.35f):fallback;
 }
 public readonly Vector3 Surface;
 public readonly float Forward;
 public WearableFit(Rig rig,Vector3 adjustment):this(rig,adjustment,1f){}
 public WearableFit(Rig rig,Vector3 adjustment,float surfaceStrength):this(rig,adjustment,surfaceStrength,new FitValues(),0){}
 public WearableFit(Rig rig,Vector3 adjustment,float surfaceStrength,FitValues settings,int detail){
  Settings=settings;Revision=settings.Revision;Detail=detail;Detailed=detail==0;
  Profile=EquipmentProfile.Get(rig.P,rig.Skin);
  this.rig=rig;scale=rig.P.scale;Adjustment=adjustment;
  var src=new Dictionary<string,(Transform t,Matrix4x4 bind)>();
  foreach(var part in rig.Drivers){
   var bb=part.bones;var binds=part.sharedMesh.bindposes;
   for(int i=0;i<bb.Length&&i<binds.Length;i++)if(bb[i]&&!src.ContainsKey(bb[i].name))
    src.Add(bb[i].name,(bb[i],binds[i].inverse));
  }
  var bones=rig.Skin.bones;var pose=rig.Skin.sharedMesh.bindposes;
  var map=new Dictionary<string,int>();
  for(int i=0;i<bones.Length&&i<pose.Length;i++)if(bones[i])map[bones[i].name]=i;
  foreach(var j in rig.P.joints){
   if(!src.TryGetValue(j.driver,out var d)||!map.TryGetValue(j.source,out int index))continue;
   var m=pose[index].inverse;
   var pair=new JointPair{source=d.t,host=d.bind,target=bones[index],avatar=m,b=(Vector3)m.GetColumn(3)*scale,zone=Region.Torso};
   joints[d.t]=pair;names[j.source]=pair;
  }
  if(!names.TryGetValue(rig.P.root,out var root)||!names.TryGetValue("head",out var head))return;
  var limbs=rig.P.chains;
  var arms=limbs.Where(c=>rig.P.palms!=null&&Array.Exists(rig.P.palms,h=>h.wrist==c.end)||c.end.StartsWith("hand_",StringComparison.Ordinal)).ToArray();
  var legs=limbs.Except(arms).ToArray();
  if(arms.Length!=2||legs.Length!=2)return;
  JointPair Joint(Limb l)=>names[l.start];
  float Width(Limb[] ls)=>Ratio(Mathf.Abs(Joint(ls[0]).b.x-Joint(ls[1]).b.x),Mathf.Abs(Joint(ls[0]).a.x-Joint(ls[1]).a.x));
  float Length(Limb[] ls,Region zone){
   float a=0,b=0;
   foreach(var l in ls){
    var u=names[l.start];var v=names[l.mid];var w=names[l.end];
    u.zone=v.zone=w.zone=zone;
    a+=Vector3.Distance(u.a,v.a)+Vector3.Distance(v.a,w.a);
    b+=Vector3.Distance(u.b,v.b)+Vector3.Distance(v.b,w.b);
   }
   return Ratio(b,a);
  }
  pelvis=root.a;hip=root.b;
  shoulders=(Joint(arms[0]).a+Joint(arms[1]).a)*.5f;
  chest=(Joint(arms[0]).b+Joint(arms[1]).b)*.5f;
  rise=shoulders.y-pelvis.y;
  if(rise<.12f||chest.y-hip.y<.12f)return;
  float width=Width(arms),hips=Width(legs),height=Ratio(chest.y-hip.y,rise);
  float arm=Length(arms,Region.Arm),leg=Length(legs,Region.Leg);
  Overall=Ratio(head.b.y-(names[legs[0].end].b.y+names[legs[1].end].b.y)*.5f,
                head.a.y-(names[legs[0].end].a.y+names[legs[1].end].a.y)*.5f);
  // Across the torso, depth is an estimate: the skeleton has no skin thickness.
  Torso=new Vector3(width,height,Mathf.Sqrt(width*Overall));
  Waist=new Vector3(hips,height,Mathf.Sqrt(hips*Overall));
  float span=Mathf.Abs(Joint(arms[0]).a.x-Joint(arms[1]).a.x)*.5f;
  if(Detailed&&surfaceStrength>0&&span>.06f&&scale>0){
   var outline=TorsoSurface.Get(rig.Skin,root.target,head.target,hip/scale,chest/scale);
   if(outline!=null&&outline.width>0&&outline.front>0&&outline.back>0){
    Surface=new Vector3(outline.width,outline.front,outline.back)*scale;
    float influence=Mathf.Clamp01(surfaceStrength);
    // Model the host garment from half shoulder span. Allow 16 mm per
    // side and 30 mm total fore/aft. Bias translation toward the front
    // so an open coat or cape at the back cannot pull the vest too far.
    // These are bounded population estimates, not asset measurements.
    float x=(Surface.x+.016f)/span;
    float z=(Surface.y+Surface.z+.030f)/(span*1.63f);
    Forward=Mathf.Clamp(Surface.y*.65f-Surface.z*.35f-span*.42f*Torso.z-.002f,-.014f,.012f)*influence;
    Torso=new Vector3(Mathf.Lerp(width,Mathf.Clamp(x,width*.9f,width*1.025f),influence),height,
      Mathf.Lerp(Torso.z,Mathf.Clamp(z,Torso.z*.90f,Torso.z*1.065f),influence));
   }
  }
  Arm=new Vector3(arm,arm,arm);
  Leg=new Vector3(Mathf.Sqrt(hips*leg),leg,Mathf.Sqrt(hips*leg));
  root.zone=Region.Waist;head.zone=Region.Head;
  eye=Profile.Eyes?Profile.eye:head.b+Vector3.up*.05f+Vector3.forward*.012f;
  // Prefer the compact facial shell. Hair, hats and large accessories must
  // not inflate head dimensions. The fallback uses the neck/head distance.
  float neck=names.TryGetValue("neck_01",out var n)?Ratio(Vector3.Distance(n.b,head.b),Vector3.Distance(n.a,head.a),Overall):Overall;
  Head=Vector3.one*Mathf.Clamp(neck,.85f,1.15f);
  var mats=rig.Skin.sharedMaterials;
  for(int i=0;i<mats.Length&&i<rig.Skin.sharedMesh.subMeshCount;i++){
   if(!mats[i]||!mats[i].HasProperty("_Face")||mats[i].GetFloat("_Face")<.5f)continue;
   var bounds=rig.Skin.sharedMesh.GetSubMesh(i).bounds;
   var extent=bounds.size*scale;
   if(extent.x<.11f||extent.x>.29f||extent.y<.15f||extent.y>.39f||extent.z<.10f||extent.z>.34f)continue;
   Head=new Vector3(Mathf.Clamp(extent.x/.172f,.85f,1.30f),Mathf.Clamp(extent.y/.245f,.88f,1.22f),Mathf.Clamp(extent.z/.215f,.87f,1.25f));
   break;
  }
  // The compact face often ends at the fringe. Include skull and hair clearance.
  float visualWidth=Mathf.Clamp(Mathf.Max(Head.x,Profile.eyeGap/.068f),.90f,1.35f);
  Head=new Vector3(visualWidth,Mathf.Max(Head.y,Mathf.Lerp(1,visualWidth,.65f)),
    Mathf.Max(Head.z,Mathf.Lerp(1,visualWidth,.75f)));
  Ready=true;
 }
 public Transform AnchorFor(Transform bone){
  if(!Ready)return null;
  for(var t=bone;t;t=t.parent)if(joints.ContainsKey(t))return t;
  return null;
 }
 // Conservative fallback for standalone, small accessories. No item names
 // or tables are needed. Other placements require a Dress or explicit mount.
 public Transform LooseAnchor(Renderer item){
  if(!item||!Ready||Owns(item.transform)||item.transform==rig.Anchor||item.isPartOfStaticBatch)return null;
  var t=item.transform;
  var a=AnchorFor(t.parent);
  if(!a||(a!=t.parent&&a!=t.parent.parent)||joints.ContainsKey(t))return null;
  if(a!=rig.Anchor&&joints[a].zone!=Region.Leg)return null;
  if(t.parent!=a&&t.parent.GetComponent<Rigidbody>())return null;
  if(t.GetComponent<Collider>()||t.GetComponent<Rigidbody>())return null;
  if(!(item is MeshRenderer)||!t.TryGetComponent<MeshFilter>(out var filter)||!filter.sharedMesh)return null;
  var b=item.bounds;
  if(b.size.sqrMagnitude>.36f||(b.center-a.position).sqrMagnitude>.1225f)return null;
  return a;
 }
 public Transform Socket(Transform anchor,Region region=Region.Auto){
  if(!Ready||!anchor||!joints.TryGetValue(anchor,out var j))return null;
  bool garment=Garment(region);
  var zone=region==Region.Auto||garment?j.zone:region;
  var key=(anchor,region);
  if(sockets.TryGetValue(key,out var cached)&&cached)return cached;
  bool facial=zone==Region.Head||zone==Region.Eyes||zone==Region.Mask||zone==Region.Helmet||zone==Region.Headset;
  var size=facial?Head:zone==Region.Waist?Waist:zone==Region.Leg?Leg:zone==Region.Arm?Arm:Torso;
  var tilt=Quaternion.identity;
  var c=Settings;
  if(zone==Region.Helmet)
   size=Vector3.Scale(size,new Vector3(c["helmetWidth"],c["helmetHeight"],c["helmetDepth"]));
  if(zone==Region.Headset)size.x*=c["earWidth"];
  if(zone==Region.Eyes){
   size.x*=c["glassesWidth"];size.y=Mathf.Lerp(1,Head.y,.42f);
   tilt=Quaternion.AngleAxis(c["tilt"],Vector3.right);
  }
  if(garment&&zone==Region.Torso){
   size.x*=region==Region.OuterTorso?1.14f:1.055f;
   size.z*=region==Region.OuterTorso?1.19f:1.075f;
  }
  size=Vector3.Scale(size,Adjustment);
  var center=j.b;
  if(zone==Region.Torso||zone==Region.Waist){
   float t=Mathf.Clamp01((j.a.y-pelvis.y)/rise);
   center=hip+(chest-hip)*t+Vector3.Scale(j.a-Vector3.Lerp(pelvis,shoulders,t),zone==Region.Waist?Waist:Torso);
   center.z+=.012f*t+Forward;
   if(garment){
    float added=region==Region.OuterTorso?c["stack"]:0;
    float room=(region==Region.Armor?c["armor"]:c["vest"])+added;
    float depth=Profile.Sample(Profile.front,.74f);
    float gap=Mathf.Clamp(depth-(Surface.y>0?Surface.y:.1f),0,.04f);
    center.z+=EquipmentProfile.Ramp(.18f,.66f,t)*(.012f+gap*.45f+room*.001f);
    if(region==Region.OuterTorso)center.y+=.013f*EquipmentProfile.Ramp(.5f,.95f,t);
   }
  }else if(facial&&j.zone==Region.Head){
   if(zone==Region.Eyes){
    // Eye bones are rotation centres, not the front surface of the lenses.
    center=eye+new Vector3(0,c["glassesLift"],c["glassesForward"])*.001f-
     tilt*Vector3.Scale(new Vector3(0,.057f,.045f),size);
   }else if(zone==Region.Headset){
    center.y=eye.y-.056f*size.y+c["earLift"]*.001f;
   }else if(zone==Region.Mask){
    center.y=eye.y-.056f*size.y;center.z+=.014f+c["faceForward"]*.001f;
   }else{
    center.y=eye.y-.026f*size.y+c["helmetLift"]*.001f;
    center.z-=.011f;
    center.z+=c["helmetForward"]*.001f;
   }
  }
  neutral[key]=Matrix4x4.TRS(center,tilt,size)*Matrix4x4.Rotate(j.host.rotation);
  var frame=new GameObject("CB Wearable Frame").transform;
  created.Add(frame);frame.SetParent(j.target,false);
  var inv=Quaternion.Inverse(j.avatar.rotation);
  frame.localRotation=inv*tilt;
  frame.localPosition=inv*(center-j.b)/scale;
  frame.localScale=size/scale;
  var socket=new GameObject("CB Wearable Socket").transform;
  socket.SetParent(frame,false);socket.localRotation=j.host.rotation;
  sockets[key]=socket;
  return socket;
 }
 public bool Owns(Transform t)=>t&&t.IsChildOf(rig.Model.transform);
 public void Dispose(){
  foreach(var t in created)if(t){
   if(Application.isPlaying)Object.Destroy(t.gameObject);else Object.DestroyImmediate(t.gameObject);
  }
  created.Clear();sockets.Clear();
 }
}
}
