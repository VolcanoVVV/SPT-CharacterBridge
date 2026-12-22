using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using CharacterBridge;
using Object=UnityEngine.Object;

// Run with MeleeGripTests.cs and PreviewHeldTests.cs in an isolated Unity editor project containing
// Assets/Runtime. Set CB_GAME to the SPT root and copy Author/upper.paths next
// to the project folder. Uses real role bundles and synthetic arm trajectories.
public static class MotionProbe {
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}

 public static void Run(){
  foreach(var id in new[]{"Seed","Evelyn"})Test(id);
  Debug.Log("MOTION PASS");
 }
 static void Test(string id){
  string dir=Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods/Volcano-"+id+"/bundles");
  var pack=AssetBundle.LoadFromFile(Path.Combine(dir,"characterbridge",id.ToLowerInvariant()+".bundle"));
  var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
  var prefab=pack.LoadAllAssets<GameObject>().Single();
  var paths=File.ReadAllLines("../upper.paths");
  var root=new GameObject("test");
  var bones=paths.Select(x=>new GameObject(x.Split('/').Last()).transform).ToArray();
  var parts=new List<SkinnedMeshRenderer>();var sources=new List<AssetBundle>();
  foreach(var part in new[]{"head","top","bottom"}){
   var bundle=AssetBundle.LoadFromFile(Path.GetFullPath(dir+"/volcano_"+id.ToLowerInvariant()+"/"+part+".bundle"));
   sources.Add(bundle);var orig=bundle.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
   var sm=new GameObject(part).AddComponent<SkinnedMeshRenderer>();sm.sharedMesh=orig.sharedMesh;sm.bones=bones;sm.rootBone=bones[0];sm.sharedMaterials=orig.sharedMaterials;parts.Add(sm);
  }
  var bind=parts[0].sharedMesh.bindposes;
  for(int i=0;i<bones.Length;i++){
   var m=bind[i].inverse;bones[i].SetParent(root.transform,false);bones[i].SetPositionAndRotation(m.GetColumn(3),m.rotation);
  }
  for(int i=0;i<paths.Length;i++){
   var parent=paths.Where(x=>paths[i].StartsWith(x+"/")).OrderByDescending(x=>x.Length).FirstOrDefault();
   if(parent!=null)bones[i].SetParent(bones[Array.IndexOf(paths,parent)],true);
  }
  var matcher=new Matcher(p);
  if(matcher.Groups(parts.Take(2)).Any())throw new Exception("不完整套装被错误识别");
  using(var rig=new Rig(p,prefab,matcher.Groups(parts).Single())){

   rig.Show();rig.SetPreview(true);rig.UpdatePose();
   Transform Host(string n)=>bones.Single(b=>b.name=="Base Human"+n);
   Check(rig.SupportsHands,"test requires mapped fingers");
   Transform Display(string n){
    var joint=p.joints.Single(j=>j.driver=="Base Human"+n);
    return rig.Skin.bones.First(b=>b&&b.name==joint.source);
   }
   var dst=Display("RPalm");
   var startScale=dst.localScale;
   var wrist=Host("RPalm");
   var item=new GameObject("test prop").transform;
   item.SetParent(rig.Anchor,false);
   var cam=new GameObject("preview").AddComponent<Camera>();cam.enabled=false;
   var view=new RenderOffset();
   var settings=new HandValues();
   rig.SetPreview(false);
   var q=MotionContacts.Quality.High;
   var head=Host("Head");var face=Display("Head");var chest=Host("Spine3");
   var left=Host("LPalm");var leftDst=Display("LPalm");
   var a0=Host("RUpperarm");var b0=Host("LUpperarm");
   var ar=a0.localRotation;var br=b0.localRotation;
   var foreR=Host("RForearm1");var foreL=Host("LForearm1");
   var er=foreR.localRotation;var el=foreL.localRotation;
   void SetArm(bool right,Vector3 goal){
    var a=right?a0:b0;var b=right?foreR:foreL;var c=right?wrist:left;
    a.localRotation=right?ar:br;b.localRotation=right?er:el;
    var ab=Vector3.Distance(a.position,b.position);var bc=Vector3.Distance(b.position,c.position);
    var dir=goal-a.position;float d=Mathf.Clamp(dir.magnitude,Mathf.Abs(ab-bc)+.001f,ab+bc-.001f);dir.Normalize();
    float x=(ab*ab-bc*bc+d*d)/(2*d);
    var bend=Vector3.ProjectOnPlane(Vector3.down+Vector3.right*(right?.35f:-.35f),dir).normalized;
    var mid=a.position+dir*x+bend*Mathf.Sqrt(Mathf.Max(0,ab*ab-x*x));
    a.rotation=Quaternion.FromToRotation(b.position-a.position,mid-a.position)*a.rotation;
    b.rotation=Quaternion.FromToRotation(c.position-b.position,a.position+dir*d-b.position)*b.rotation;
   }
   var plane=GameObject.CreatePrimitive(PrimitiveType.Cube);
   plane.transform.localScale=new Vector3(50,.1f,50);plane.transform.position=Vector3.down*.05f;
   Physics.SyncTransforms();
   var plant=new ActionGrounding(rig.Model.transform,rig.Skin,p);
   foreach(int hz in new[]{30,60,120}){
    float dt=1f/hz;
    SetArm(true,chest.position+new Vector3(.09f,.08f,.26f));
    SetArm(false,chest.position+new Vector3(-.06f,.03f,.37f));
    void Tick(HoldMotion mode)=>rig.UpdateInteraction(item,mode,1,1,settings,dt,0,q);
    for(int j=0;j<hz;j++)Tick(HoldMotion.Firearm);
    var elbow=Display("RForearm1");
    var prev=elbow.position;var hand=dst.position;
    float jump=0,handStep=0;
    for(int j=0;j<hz;j++){
     Tick(j<hz/2?HoldMotion.Reload:HoldMotion.Firearm);
     jump=Mathf.Max(jump,Vector3.Distance(prev,elbow.position));prev=elbow.position;
     handStep=Mathf.Max(handStep,Vector3.Distance(hand,dst.position));hand=dst.position;
    }
    var walk=new WalkHarness();walk.Run(rig,plant,dt);
    var th=Host("RThigh1");var calf=Host("RCalf");var foot=Host("RFoot");
    var hip=Display("RThigh1");var knee=Display("RCalf");var ankle=Display("RFoot");
    var ro=foot.rotation;
    var start=th.rotation;var middle=calf.rotation;
    void Point(Transform a,Transform b,float degrees){
     a.rotation=Quaternion.FromToRotation(b.position-a.position,Quaternion.AngleAxis(degrees,Vector3.left)*Vector3.down)*a.rotation;
    }
    float drop=0,spread=0,min=999,max=-999,err=0;
    float u0=Vector3.Distance(hip.position,knee.position),l0=Vector3.Distance(knee.position,ankle.position);
    for(int j=0;j<=2*hz;j++){
     float phase=2*Mathf.PI*j/hz;
     float swing=20*Mathf.Sin(phase),flex=22+10*Mathf.Cos(phase);
     Point(th,calf,swing+flex*.5f);Point(calf,foot,swing-flex*.5f);foot.rotation=ro;
     rig.UpdatePose(1);
     var pos=rig.Model.transform.position;
     float Bend()=>Vector3.Angle(knee.position-hip.position,ankle.position-knee.position);
     err=Mathf.Max(err,Mathf.Abs(Bend()-flex));
     plant.BeginPose();walk.Plant(rig,plant,dt);
     float delta=rig.Model.transform.position.y-pos.y;
     min=Mathf.Min(min,delta);max=Mathf.Max(max,delta);
     drop=Mathf.Max(drop,Mathf.Abs(delta));spread=Mathf.Max(spread,Mathf.Abs(Bend()-flex));
     Check(Mathf.Abs(Vector3.Distance(hip.position,knee.position)-u0)<.0001f&&Mathf.Abs(Vector3.Distance(knee.position,ankle.position)-l0)<.0001f,"leg length");
    }
    th.rotation=start;calf.rotation=middle;foot.rotation=ro;
    Check(err<.3f&&drop<.0001f&&jump<.012f&&handStep<.017f,id+" transition or leg regression");
    Debug.Log($"MOTION {id} fps={hz} drop={1000*drop:F2}mm range={1000*(max-min):F2}mm kneeError={err:F2} plantedError={spread:F2} elbow={jump*1000:F2}mm hand={handStep*1000:F2}mm");
   }
   Object.DestroyImmediate(plane);
   Object.DestroyImmediate(cam.gameObject);
  }
  foreach(var part in parts)Object.DestroyImmediate(part.gameObject);
  Object.DestroyImmediate(root);
  foreach(var source in sources)source.Unload(true);
  pack.Unload(true);
 }
}
