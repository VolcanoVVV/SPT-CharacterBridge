using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;

// Run with MeleeGripTests.cs and PreviewHeldTests.cs in an isolated Unity editor project containing
// Assets/Runtime. Set CB_GAME to the SPT root and copy Author/upper.paths next
// to the project folder. Uses real role bundles and synthetic arm trajectories.
public static class InteractionTests {
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 public static void Run()=>Run(false);
 public static void Rifles()=>Run(true);
 public static void Props()=>Run(false,true);
 static void Run(bool rifles,bool props=false){
  var mods=Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods");
  int count=0;
  foreach(string dir in Directory.GetDirectories(mods,"Volcano-*").OrderBy(x=>x)){
   string id=Path.GetFileName(dir).Substring("Volcano-".Length);
   if(!File.Exists(Path.Combine(dir,"bundles/characterbridge",id.ToLowerInvariant()+".bundle")))continue;
   Test(id,rifles,props);count++;
  }
  Check(count>0,"no installed test roles");

  if(!rifles&&!props)MeleeGripTests.Run();
  Debug.Log("INTERACTION complete");
 }
 static void Test(string id,bool rifles,bool props){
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
   foreach(int hz in new[]{30,60,120}){
    float dt=1f/hz;
    if(props){
     var supportGoal=chest.position+new Vector3(-.06f,.03f,.37f);
     SetArm(true,chest.position+new Vector3(.09f,.08f,.26f));SetArm(false,supportGoal);
     float worst=0,late=0;
     foreach(var mode in new[]{HoldMotion.Melee,HoldMotion.Throwable,HoldMotion.Consume,HoldMotion.Treat,
            HoldMotion.Reload,HoldMotion.Inspect,HoldMotion.Interact,HoldMotion.Device,HoldMotion.QuickUse}){
      foreach(var part in new[]{TreatmentSite.Common,TreatmentSite.RightArm}){
       if(mode!=HoldMotion.Treat&&part!=TreatmentSite.Common)continue;
       bool other=part==TreatmentSite.RightArm;
       var driver=other?left:wrist;
       var achieved=other?leftDst:dst;
       item.SetPositionAndRotation(driver.position+driver.forward*.07f,driver.rotation);
       for(int f=0;f<hz/2;f++)rig.UpdateInteraction(item,mode,1,1,settings,dt,0,q,part);
       var sample=other?rig.LeftContact:rig.RightContact;
       worst=Mathf.Max(worst,sample.after);
       var factor=Mathf.Lerp(1,rig.ItemScale,p.ik);
       var localPoint=item.InverseTransformPoint(rig.ItemPivot+(sample.target-rig.ItemOffset-rig.ItemPivot)/factor);
       var localPalm=achieved.InverseTransformPoint(sample.actual);
       item.position+=new Vector3(.03f,-.012f,.018f);
       item.rotation=Quaternion.AngleAxis(12,Vector3.up)*item.rotation;
       var original=rig.Model.transform.position;
       rig.Model.transform.position+=Vector3.down*.045f;
       var relative=item.localPosition;
       view.Apply(cam,item,rig.ItemOffset,rig.ItemPivot,factor);
       float error=Vector3.Distance(item.TransformPoint(localPoint),achieved.TransformPoint(localPalm));
       late=Mathf.Max(late,error);
       view.After(cam);
       Check(item.localPosition.Equals(relative),"prop restore");
       rig.Model.transform.position=original;
       Check(error<.0001f&&sample.after<.0001f,id+" "+mode+" late "+error);
       if(mode==HoldMotion.Device||mode==HoldMotion.QuickUse)Check(rig.ItemScale==1,"device scaled");
       item.SetParent(root.transform,true);
       Check(!rig.MatchesGrip(item),"released prop");
       item.SetParent(rig.Anchor,true);
      }
     }
     var auxiliary=new GameObject("left prop").transform;
     auxiliary.SetParent(left,false);
     var auxView=new RenderOffset();
     foreach(bool alone in new[]{true,false}){
      if(alone)rig.UpdatePose(1,0);
      else rig.UpdateInteraction(item,HoldMotion.Interact,1,1,settings,dt,2,q);
      Check(rig.CaptureOffhand(auxiliary),"auxiliary channel");
      var basePoint=auxiliary.localPosition;
      var torso=rig.Model.transform.position;
      rig.Model.transform.position+=new Vector3(-.015f,.02f,.03f);
      Check(rig.TryOffhandOffset(auxiliary,out var auxShift),"left prop missing");
      auxView.Apply(cam,auxiliary,auxShift);
      Check(Vector3.Distance(leftDst.position,auxiliary.position)<.0001f,"left-hand follow");
      auxView.After(cam);
      Check(auxiliary.localPosition.Equals(basePoint),"left prop restore");
      rig.Model.transform.position=torso;
      auxiliary.gameObject.SetActive(false);
      Check(!rig.TryOffhandOffset(auxiliary,out _),"inactive left prop");
      auxiliary.gameObject.SetActive(true);
      auxiliary.SetParent(root.transform,true);
      Check(!rig.TryOffhandOffset(auxiliary,out _),"pooled left prop");
      auxiliary.SetParent(left,false);auxiliary.localPosition=basePoint;
     }
     Check(!rig.CaptureOffhand(item),"overlapping weapon");
     rig.UpdateInteraction(item,HoldMotion.Reload,1,1,settings,dt,0,q);
     Check(!rig.CaptureOffhand(auxiliary),"magazine owns support hand");
     rig.UpdateInteraction(item,HoldMotion.Treat,1,1,settings,dt,0,q,TreatmentSite.RightArm);
     Check(!rig.CaptureOffhand(auxiliary),"left treatment owns support hand");
     rig.UpdatePose();
     Check(!rig.TryOffhandOffset(auxiliary,out _),"stale offhand");
     Object.DestroyImmediate(auxiliary.gameObject);
     Debug.Log($"PROPS {id} hz={hz} arm={rig.ArmRatio:F3} pose={worst*1000:F3} late={late*1000:F3} mm");
     rig.UpdatePose();
     continue;
    }
    if(rifles){
     // Stress a shared firearm grip, including an unreachable low carry and
     // a post-pose weapon/character adjustment before the camera renders.
     float maxGrip=0,maxLate=0,maxSupport=0;
     for(int frame=0;frame<hz;frame++){
      float t=frame*(2*Mathf.PI/hz);
      var point=chest.position+new Vector3(.12f+.12f*Mathf.Sin(t),.03f+.36f*Mathf.Cos(t),.34f);
      SetArm(true,point);SetArm(false,point+new Vector3(-.16f,.02f,.18f));
      item.SetPositionAndRotation(wrist.position+wrist.forward*.07f,wrist.rotation);
      rig.UpdateInteraction(item,HoldMotion.Firearm,1,1,settings,dt,0,q);
      var grip=rig.RightContact;
      maxGrip=Mathf.Max(maxGrip,grip.after);
      maxSupport=Mathf.Max(maxSupport,rig.LeftContact.after);
      float factor=Mathf.Lerp(1,rig.ItemScale,p.ik);
      var localGrip=item.InverseTransformPoint(rig.ItemPivot+(grip.target-rig.ItemOffset-rig.ItemPivot)/factor);
      var palm=dst.InverseTransformPoint(grip.actual);
      item.position+=new Vector3(.03f,-.012f,.018f);
      item.rotation=Quaternion.AngleAxis(12,Vector3.up)*item.rotation;
      var prior=rig.Model.transform.position;
      rig.Model.transform.position+=Vector3.down*.045f;
      var localPos=item.localPosition;
      var localScale=item.localScale;
      view.Apply(cam,item,rig.ItemOffset,rig.ItemPivot,factor);
      maxLate=Mathf.Max(maxLate,Vector3.Distance(item.TransformPoint(localGrip),dst.TransformPoint(palm)));
      view.After(cam);
      Check(item.localPosition.Equals(localPos)&&item.localScale.Equals(localScale),"camera restore");
      rig.Model.transform.position=prior;
     }
     Debug.Log($"RIFLE {id} hz={hz} pose={maxGrip*1000:F3} late={maxLate*1000:F3} support={maxSupport*1000:F3} mm");
     Check(maxGrip<.0001f&&maxLate<.0001f&&maxSupport<.001f,"shared grip "+id);
     using(var fit=new WearableFit(rig,Vector3.one)){
      var driver=fit.AnchorFor(chest);
      var socket=fit.Socket(driver,WearableFit.Region.Torso);
      Check(driver&&socket,"spine socket "+id);
      var stowed=new GameObject("back weapon").transform;
      stowed.SetParent(driver,false);
      stowed.localPosition=new Vector3(.16f,.03f,-.17f);
      var stowPosition=stowed.localPosition;
      using(var carry=new CarriedVisual(stowed,driver,socket)){
       carry.Apply(cam,false,true,.8f,item);
       Check(Vector3.Distance(stowed.position,socket.TransformPoint(stowPosition))<.0001f,"back socket");
       carry.Restore(cam);
       Check(stowed.localPosition.Equals(stowPosition)&&stowed.localScale.Equals(Vector3.one),"back restore");
       carry.Apply(cam,false,true,.8f,stowed);
       Check(stowed.localPosition.Equals(stowPosition)&&stowed.localScale.Equals(Vector3.one),"held exclusion");
      }
      Object.DestroyImmediate(stowed.gameObject);
     }
     var oldParent=item.parent;
     item.SetParent(root.transform,true);
     Check(!rig.MatchesGrip(item),"pooled visual changed parent");
     item.SetParent(oldParent,true);
     foreach(int tier in new[]{1,2}){
      item.SetPositionAndRotation(wrist.position,wrist.rotation);
      rig.UpdateInteraction(item,HoldMotion.Firearm,1,0,settings,dt,tier,q);
      if(tier==2)Check((wrist.position+rig.ItemOffset-dst.position).magnitude<.0001f,"far grip");
      else Check(rig.RightContact.after<.0001f,"medium grip");
     }
     rig.UpdateInteraction(item,HoldMotion.Released,1,1,settings,dt,0,q);
     Check(rig.ItemOffset==Vector3.zero&&rig.ItemScale==1,"stationary weapon");
     rig.UpdatePose();
     continue;
    }
    var support=chest.position+new Vector3(-.06f,.03f,.37f);
    var free=rig.Anchor.position+new Vector3(-.25f,-.1f,.09f);
    SetArm(true,chest.position+new Vector3(.09f,.08f,.26f));SetArm(false,support);
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    void Shared(float height,float scale){for(int i=0;i<hz/2;i++)rig.UpdateContacts(item,height,scale,settings,dt,0,q);}
    Shared(1,1);var before=rig.ItemOffset;
    SetArm(false,free);Shared(1,1);
    float drag=Vector3.Distance(before,rig.ItemOffset);
    SetArm(true,head.position+new Vector3(.03f,.01f,.14f));
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    Shared(0,0);
    float mouth=(face.position-head.position-rig.ItemOffset).magnitude;
    float leftGrip=rig.LeftContact.weight;
    SetArm(true,a0.position+new Vector3(.19f,.4f,.52f));
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    Shared(0,0);
    Debug.Log($"BASE {id} fps={hz} drag={drag*1000:F2}mm face={mouth*1000:F2}mm left={leftGrip:F2} throw={rig.RightContact.after*1000:F2}mm");
    void Step(HoldMotion mode,TreatmentSite site=TreatmentSite.Common,int tier=0){
     item.SetPositionAndRotation(wrist.position,wrist.rotation);
     rig.UpdateInteraction(item,mode,1,1,settings,dt,tier,q,site);
    }
    void Settle(HoldMotion mode,TreatmentSite site=TreatmentSite.Common){
     for(int i=0;i<hz/2;i++)Step(mode,site);
    }
    void VerifyPrimary(bool l=false){
     var sample=l?rig.LeftContact:rig.RightContact;
     Check(sample.after<.00005f&&sample.weight>.9f,id+" "+rig.CurrentHold+" primary "+sample.after+" weight "+sample.weight);
     Check(dst.localScale==startScale,"bone scaling");
    }
    Settle(HoldMotion.Throwable);VerifyPrimary();
    Check(rig.LeftContact.weight==0&&rig.ItemScale==1,"released support");
    Step(HoldMotion.Released);
    Check(rig.ItemOffset==Vector3.zero&&rig.RightContact.weight==0&&rig.ItemScale==1,"throw release");
    SetArm(true,head.position+new Vector3(.03f,.01f,.14f));
    Settle(HoldMotion.Consume);VerifyPrimary();
    float foodError=(face.position-head.position-rig.ItemOffset).magnitude;
    Check(rig.LeftContact.weight==0,"free hand consuming");
    float siteError=0;
    foreach(var site in new[]{TreatmentSite.Chest,TreatmentSite.Stomach,TreatmentSite.LeftArm,TreatmentSite.RightArm,TreatmentSite.LeftLeg,TreatmentSite.RightLeg,TreatmentSite.Head,TreatmentSite.Common}){
     bool l=site==TreatmentSite.RightArm;
     var point=site==TreatmentSite.Head?head:site==TreatmentSite.LeftArm?aPosition(false):l?aPosition(true):
      site==TreatmentSite.LeftLeg?Host("LThigh1"):site==TreatmentSite.RightLeg?Host("RThigh1"):site==TreatmentSite.Chest?chest:rig.Anchor;
     Transform aPosition(bool right)=>right?a0:b0;
     SetArm(!l,point.position+Vector3.forward*.12f);
     Settle(HoldMotion.Treat,site);VerifyPrimary(l);
     if(l)Check(rig.RightContact.weight==0,"treated arm");
     if(site==TreatmentSite.Chest)siteError=(Display("Spine3").position-chest.position-rig.ItemOffset).magnitude;
    }
    SetArm(true,chest.position+new Vector3(.09f,.08f,.26f));
    float drift=0;
    foreach(var mode in new[]{HoldMotion.Reload,HoldMotion.Inspect,HoldMotion.Interact}){
     SetArm(false,support);
     Shared(1,1);
     Settle(mode);VerifyPrimary();var reference=rig.ItemOffset;
     SetArm(false,free);Settle(mode);VerifyPrimary();
     drift=Mathf.Max(drift,Vector3.Distance(reference,rig.ItemOffset));
     Check(drift<.00005f,id+" supporting hand moved firearm "+drift);
     if(mode==HoldMotion.Interact)Check(rig.LeftContact.weight==0,"world action locked");
    }
    // Animate the magazine under a scaled weapon without moving the real prop.
    var slot=new GameObject("mod_magazine").transform;slot.SetParent(item,false);
    var mag=new GameObject("test magazine").transform;mag.SetParent(slot,false);
    var supportView=new MagazineVisual();
    Settle(HoldMotion.Reload);
    mag.position=left.position;
    item.position+=new Vector3(.018f,.01f,-.02f);
    item.rotation=Quaternion.AngleAxis(5,Vector3.up)*item.rotation;
    var local=mag.localPosition;var origin=item.localPosition;
    var delta=rig.MagazineOffset;
    view.Apply(cam,item,rig.ItemOffset,rig.ItemPivot,Mathf.Lerp(1,rig.ItemScale,p.ik));
    var scaled=mag.position;
    supportView.Apply(cam,item,rig);
    Check((mag.position-scaled-delta).magnitude<.00005f,id+" mag attachment");
    supportView.After(cam);view.After(cam);
    Check(local.Equals(mag.localPosition)&&origin.Equals(item.localPosition),"mag restore");
    mag.SetParent(root.transform,true);
    var loose=mag.position;supportView.Apply(cam,item,rig);
    Check(mag.position==loose,"detached mag");supportView.Restore();
    Object.DestroyImmediate(mag.gameObject);Object.DestroyImmediate(slot.gameObject);
    SetArm(false,support);
    Step(HoldMotion.World);
    Check(rig.ItemOffset==Vector3.zero&&rig.ItemScale==1&&rig.LeftContact.weight==0,"empty interaction");
    Vector3 Center(Func<string,Transform> bone,float width){
     var a=bone("LDigit21").position;var d=bone("LDigit51").position;
     var w=bone("LPalm").position;
     var f=(a+bone("LDigit31").position+bone("LDigit41").position+d)*.25f-w;
     return w+f*.78f-Vector3.Cross(f,a-d).normalized*(width*.16f);
    }
    var leftWidth=Vector3.Distance(Host("LDigit21").position,Host("LDigit51").position);
    var target=Center(Host,leftWidth);
    float WorldGap()=>Vector3.Distance(Center(Display,p.hands.sides[0].width),target);
    float worldError=WorldGap();
    var chestDuring=Display("Spine3").rotation;
    var headDuring=face.rotation;
    var collar=p.joints.FirstOrDefault(j=>j.driver=="Base HumanLCollarbone");
    var reachRot=collar==null?Quaternion.identity:Display("LCollarbone").localRotation;
    rig.UpdatePose();
    float originalGap=WorldGap();
    float lean=Quaternion.Angle(chestDuring,Display("Spine3").rotation);
    Check(lean<=3.1f&&Quaternion.Angle(headDuring,face.rotation)<.1f,"scene reach limit");
    float collarAngle=collar==null?0:Quaternion.Angle(reachRot,Display("LCollarbone").localRotation);
    Check(collarAngle<14.1f,"clavicle limit");
    Check(worldError<originalGap+.0002f,id+" empty reach regressed "+worldError+" vs "+originalGap);
    foreach(var tool in new[]{HoldMotion.Melee,HoldMotion.Throwable}){
     rig.UpdateInteraction(item,tool,1,0,settings,dt,0,q,TreatmentSite.Common,true);
     Check(rig.LeftContact.weight==0&&WorldGap()<originalGap+.0002f,"item + reach");
    }
    Settle(HoldMotion.Interact);
    Check(WorldGap()<originalGap+.0002f,id+" armed reach regressed");
    SetArm(false,b0.position+new Vector3(-.85f,.1f,.91f));
    target=Center(Host,leftWidth);
    Settle(HoldMotion.Interact);
    float beyond=WorldGap();
    var farPoint=leftDst.position;
    Step(HoldMotion.Interact);
    Check(Vector3.Distance(farPoint,leftDst.position)<.0001f,"limited reach drift");
    SetArm(false,support);
    Shared(1,1);
    var originalSupport=leftDst.position;
    Step(HoldMotion.Interact);
    float firstSample=Vector3.Distance(leftDst.position,originalSupport);
    Settle(HoldMotion.Interact);
    var distance=Vector3.Distance(leftDst.position,originalSupport);
    Check(firstSample<=distance*.4f+.008f,id+" abrupt hand transfer "+firstSample+" vs "+distance);
    // Low precision / opt-out and re-entry. Preserve host hierarchy and wrist scale.
    var savedIk=p.ik;p.ik=0;
    Step(HoldMotion.Throwable);
    Check(rig.ItemOffset==Vector3.zero&&rig.ItemScale==1,"zero IK");
    p.ik=savedIk;
    Step(HoldMotion.Consume,TreatmentSite.Common,1);
    Check(rig.CurrentHold==HoldMotion.Consume,"medium");
    rig.UpdateInteraction(item,HoldMotion.Throwable,1,0,settings,dt,0,MotionContacts.Quality.Legacy);
    Check(rig.RightContact.weight==0&&Vector3.Distance(wrist.position+rig.ItemOffset,dst.position)<.00005f,"legacy");
    rig.UpdateInteraction(null,HoldMotion.Consume,1,1,settings,dt,0,q);
    Check(rig.CurrentHold==HoldMotion.Released&&rig.ItemOffset==Vector3.zero,"visual lost");
    Step(HoldMotion.Reload,TreatmentSite.Common,2);
    Check(rig.RightContact.weight==0&&Vector3.Distance(wrist.position+rig.ItemOffset,dst.position)<.00005f,"distant grip");
    rig.UpdatePose();
    Check(rig.CurrentHold==HoldMotion.Shared&&rig.ItemOffset==Vector3.zero,"empty");
    Check(foodError<.0001f&&siteError<.0001f&&worldError<.0001f,"body reference");
    long bytes=0;
    if(hz==60){
     Settle(HoldMotion.Reload);
     long start=GC.GetAllocatedBytesForCurrentThread();
     for(int i=0;i<120;i++){Step(HoldMotion.Reload);var deltaNow=rig.ItemOffset;}
     bytes=GC.GetAllocatedBytesForCurrentThread()-start;
     Debug.Log($"ALLOC {id} 120 updates={bytes}");
    }
    Debug.Log($"CHECK {id} fps={hz} drag={drift*1000:F4}mm face={foodError*1000:F2}mm chest={siteError*1000:F2}mm world={worldError*1000:F2}mm old={originalGap*1000:F2}mm limit={beyond*1000:F2}mm first={firstSample*1000:F2}mm clavicle={collarAngle:F2} lean={lean:F3}");
   }
   Object.DestroyImmediate(cam.gameObject);
  }
  foreach(var part in parts)Object.DestroyImmediate(part.gameObject);
  Object.DestroyImmediate(root);
  foreach(var source in sources)source.Unload(true);
  pack.Unload(true);
 }
}
