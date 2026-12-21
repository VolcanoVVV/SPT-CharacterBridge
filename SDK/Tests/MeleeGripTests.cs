using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;

// Run with PreviewHeldTests.cs in an isolated Unity editor project containing
// Assets/Runtime. Set CB_GAME to the SPT root and copy Author/upper.paths next
// to the project folder. Uses real role bundles and synthetic arm trajectories.
public static class MeleeGripTests {
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 public static void Run(){
  var mods=Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods");
  int count=0;
  foreach(string dir in Directory.GetDirectories(mods,"Volcano-*").OrderBy(x=>x)){
   string id=Path.GetFileName(dir).Substring("Volcano-".Length);
   if(!File.Exists(Path.Combine(dir,"bundles/characterbridge",id.ToLowerInvariant()+".bundle")))continue;
   Test(id);count++;
  }
  Check(count>0,"no installed test roles");
  PreviewHeldTests.Run();
  Debug.Log("GRIP complete");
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
   // Derive the expected free wrist independently of the solver's error metric.
   foreach(var side in new[]{"L","R"}){
    var u=Host(side+"Upperarm");var e=Host(side+"Forearm1");var h=Host(side+"Palm");
    var a=Display(side+"Upperarm");var b=Display(side+"Forearm1");var c=Display(side+"Palm");
    var upperSpan=Vector3.Distance(a.position,b.position);
    var lowerSpan=Vector3.Distance(b.position,c.position);
    var target=a.position+(e.position-u.position).normalized*upperSpan+(h.position-e.position).normalized*lowerSpan;
    var freeWrist=c.position;
    if(p.ik>=.99999f&&p.chains.Any(chain=>chain.end==c.name&&chain.tipLift==0))
     Check(Vector3.Distance(freeWrist,target)<.0001f,id+" free wrist "+side);
    rig.UpdatePose(0);
    var legacy=c.position;
    rig.UpdateRelaxedPose(0,0,0);
    Check(Vector3.Distance(legacy,c.position)<.0001f,id+" disabled free IK "+side);
    rig.UpdateRelaxedPose(1,0,0);
    Check(Vector3.Distance(freeWrist,c.position)<.0001f,id+" free pose mismatch "+side);
    Check(Mathf.Abs(Vector3.Distance(a.position,b.position)-upperSpan)<.00001f&&
          Mathf.Abs(Vector3.Distance(b.position,c.position)-lowerSpan)<.00001f,id+" arm stretched "+side);
    rig.UpdatePose();
   }
   var startScale=dst.localScale;
   var wrist=Host("RPalm");
   var item=new GameObject("melee").transform;
   item.SetParent(rig.Anchor,false);
   var cam=new GameObject("preview").AddComponent<Camera>();cam.enabled=false;
   var view=new RenderOffset();
   var settings=new HandValues();
   void Aim(string side,Vector3 dir){
    var a=Host(side+"Upperarm");var w=Host(side+"Palm");
    a.rotation=Quaternion.FromToRotation(w.position-a.position,dir)*a.rotation;
   }
   var right=Host("RUpperarm");var left=Host("LUpperarm");
   var r0=right.localRotation;var l0=left.localRotation;
   var upper=Display("RUpperarm");var fore=Display("RForearm1");
   var supportWrist=Display("LPalm");
   float upperLen=Vector3.Distance(upper.position,fore.position);
   float foreLen=Vector3.Distance(fore.position,dst.position);
   void LowPose(){
    foreach(var side in new[]{"R","L"}){
     var u=Host(side+"Upperarm");var e=Host(side+"Forearm1");var h=Host(side+"Palm");
     var a=Display(side+"Upperarm");var b=Display(side+"Forearm1");var c=Display(side+"Palm");
     Check(Vector3.Angle(e.position-u.position,b.position-a.position)<.3f&&
           Vector3.Angle(h.position-e.position,c.position-b.position)<.3f,id+" low melee arm "+side);
    }
   }
   foreach(int hz in new[]{30,60,120}){
    right.localRotation=r0;left.localRotation=l0;
    Aim("L",new Vector3(-.48f,-1,.12f));Aim("R",new Vector3(.48f,-1,.12f));
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    var q=MotionContacts.Quality.High;
    float dt=1f/hz;
    rig.SetPreview(true);
    for(int i=0;i<hz;i++)rig.UpdateContacts(item,1,0,settings,dt,0,q);
    var baseline=rig.RightContact.after;
    Check(rig.ItemOffset==rig.HandOffset*p.ik,"shared hold changed");
    var hostWidth=(Host("RDigit21").position-Host("RDigit51").position).magnitude;
    Vector3 Palm(Func<string,Transform> bone,float width){
     var a=bone("RDigit21").position;var d=bone("RDigit51").position;
     var origin=bone("RPalm").position;
     var f=(a+bone("RDigit31").position+bone("RDigit41").position+d)*.25f-origin;
     return origin+f*.78f+Vector3.Cross(f,a-d).normalized*(width*.16f);
    }
    var handle=new GameObject("grip point").transform;handle.SetParent(item,false);
    var originalScale=item.localScale=new Vector3(.87f,.91f,.95f);
    float worst=0,peak=0;
    var prior=dst.position;
    for(int i=0;i<2*hz;i++){
     if(i>=hz){
      float t=(i-hz)*Mathf.PI/hz;
      Aim("R",new Vector3(.48f,-Mathf.Cos(t),.12f+Mathf.Sin(t)));
      Aim("L",new Vector3(-.3f,Mathf.Sin(t),.8f));
     }
     item.SetPositionAndRotation(wrist.position,wrist.rotation);
     handle.position=Palm(Host,hostWidth);
     var before=item.localPosition;var native=wrist.position;
     rig.SetPreview(i<hz);
     rig.UpdateMeleeContacts(item,settings,dt,0,q);
     Check(rig.LeftContact.weight==0&&rig.HandOffset==Vector3.zero&&rig.ItemScale==1,"off hand or scale");
     if(i==hz-1)LowPose();
     Check(Mathf.Abs(Vector3.Distance(upper.position,fore.position)-upperLen)<.0001f&&
           Mathf.Abs(Vector3.Distance(fore.position,dst.position)-foreLen)<.0001f,id+" arm stretch");
     if(i>hz)peak=Mathf.Max(peak,Vector3.Distance(dst.position,prior)/dt);
     prior=dst.position;
     // Simulate terrain grounding and an arm clearance adjustment after Pose.
     var rootPos=rig.Model.transform.position;var wristRot=dst.localRotation;
     rig.Model.transform.position+=Vector3.up*.035f;
     dst.localRotation*=Quaternion.AngleAxis(7,Vector3.right);
     view.Apply(cam,item,rig.ItemOffset,rig.ItemPivot,rig.ItemScale);
     Check(Quaternion.Angle(item.rotation,wrist.rotation)<.1f,"melee rotation changed");
     float error=Vector3.Distance(handle.position,Palm(Display,p.hands.sides[1].width));
     worst=Mathf.Max(worst,error);
     Check(error<.00005f&&rig.RightContact.after<.00005f,"grip missed "+error);
     view.After(cam);
     rig.Model.transform.position=rootPos;dst.localRotation=wristRot;
     Check(item.localPosition.Equals(before)&&item.localScale.Equals(originalScale)&&dst.localScale==startScale&&wrist.position==native,"restore");
    }
    Check(peak<6,id+" melee discontinuity "+peak);
    // A raised attack must agree with the original IK at zero adaptation.
    var high=dst.position;
    rig.UpdateInteraction(item,HoldMotion.Melee,0,0,settings,dt,0,q);
    Check(Vector3.Distance(high,dst.position)<.0001f,id+" raised melee changed");
    right.localRotation=r0;left.localRotation=l0;
    Aim("L",new Vector3(-.48f,-1,.12f));Aim("R",new Vector3(.48f,-1,.12f));
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    rig.UpdateInteraction(item,HoldMotion.Melee,0,0,settings,dt,0,q);
    var lowLegacy=dst.position;
    rig.UpdateInteraction(item,HoldMotion.Melee,1,0,settings,dt,0,q);
    LowPose();
    var low=dst.position;
    rig.UpdateInteraction(item,HoldMotion.Melee,1,0,settings,dt,0,q,TreatmentSite.Common,true);
    var reach=supportWrist.position;
    rig.UpdateInteraction(item,HoldMotion.Melee,0,0,settings,dt,0,q,TreatmentSite.Common,true);
    Check(Vector3.Distance(reach,supportWrist.position)<.0001f,id+" active left reach changed");
    rig.UpdateInteraction(item,HoldMotion.Melee,0,0,settings,dt,0,q);
    Check(Vector3.Distance(lowLegacy,dst.position)<.0001f,id+" low opt-out drift");
    rig.UpdateMeleeContacts(item,settings,dt,0,q);
    Check(Vector3.Distance(low,dst.position)<.0001f,id+" resume low drift");
    foreach(int tier in new[]{0,1,2}){
     rig.UpdateMeleeContacts(item,settings,dt,tier,tier==0?MotionContacts.Quality.Legacy:MotionContacts.Quality.Low);
     LowPose();
     if(tier!=1)Check(Vector3.Distance(wrist.position+rig.ItemOffset,dst.position)<.00005f,"wrist fallback");
    }
    settings.Set(HandValues.Schema.Single(f=>f.key=="palm"),0);
    rig.UpdateMeleeContacts(item,settings,dt,0,q);
    Check(Vector3.Distance(wrist.position+rig.ItemOffset,dst.position)<.00005f,"palm disabled");
    settings.Set(HandValues.Schema.Single(f=>f.key=="palm"),1);
    rig.UpdateMeleeContacts(null,settings,dt,0,q);
    Check(rig.ItemOffset==Vector3.zero,"missing visual");
    rig.UpdateContacts(item,1,1,settings,dt,0,q);
    Check(rig.LeftContact.weight>0&&rig.ItemOffset==rig.HandOffset*p.ik,"gun switch");
    rig.UpdateMeleeContacts(item,settings,dt,0,q);
    rig.UpdatePose();
    Check(rig.ItemOffset==Vector3.zero&&rig.RightContact.weight==0,"empty hands");
    Object.DestroyImmediate(handle.gameObject);
    Debug.Log($"GRIP {id} fps={hz} baseline={baseline*1000:F2}mm max={worst*1000:F4}mm peak={peak:F3}m/s");
   }
   Object.DestroyImmediate(cam.gameObject);
  }
  foreach(var part in parts)Object.DestroyImmediate(part.gameObject);
  Object.DestroyImmediate(root);
  foreach(var source in sources)source.Unload(true);
  pack.Unload(true);
 }
}
