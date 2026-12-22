using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using CharacterBridge;
using Key=CharacterBridge.PreviewWeapons.Key;
using Mount=CharacterBridge.PreviewWeapons.Mount;
using Match=CharacterBridge.PreviewWeapons.Match;
using Object=UnityEngine.Object;

// Run with MeleeGripTests.cs and PreviewHeldTests.cs in an isolated Unity editor project containing
// Assets/Runtime. Set CB_GAME to the SPT root and copy Author/upper.paths next
// to the project folder. Uses real role bundles and synthetic arm trajectories.
public static class EquipmentTests {
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}

 public static void All(){Run();OrbitTests.All();}
 public static void Run(){
  CheckLoadout();
  GripCheck.Run();
  PreviewHeldTests.Run();
  foreach(var id in new[]{"Seed","Evelyn"})Test(id);
  Debug.Log("WEAPON PASS");
 }
 static void CheckLoadout(){
  var shotgun=new Key("clone-a","MP133");
  var other=new Key("clone-b","MP133");
  var pistol=new Key("clone-c","L6",Mount.Holster,false);
  var original=new Key("real-a","MP133",Mount.Sling);
  var l=new PreviewWeapons.Loadout{sling=shotgun,holster=pistol,complete=true};
  void Expect(Key hand,Mount expected,Match route,bool rifle=true){
   var m=l.Resolve(hand,rifle,out var via);
   Check(m==expected&&via==route,$"selected {m} by {via}, expected {expected} by {route}");
   foreach(var place in new[]{Mount.Sling,Mount.Back,Mount.Holster}){
    var key=l.At(place);
    if(!key.Known)continue;
    Check(l.Hide(place,key,hand,m,false)==(place==expected),"wrong visual "+place);
    Check(!l.Hide(place,key,hand,m,true),"dance "+place);
   }
  }
  // Reproduce .28: identical gun but unequal instance IDs in the copy.
  Check(original.id!=shotgun.id,"fixture must use regenerated IDs");
  Expect(original,Mount.Sling,Match.Source);
  Expect(new Key("real-a","MP133"),Mount.Sling,Match.UniqueTemplate);
  Expect(default,Mount.Sling,Match.SinglePrimary);
  Expect(default,Mount.None,Match.None,false);
  Expect(pistol,Mount.Holster,Match.Instance,false);
  Expect(new Key("real-c","L6",Mount.Holster,false),Mount.Holster,Match.Source,false);
  Expect(new Key("elsewhere","other"),Mount.None,Match.None);
  Check(l.Hide(Mount.Back,default,original,Mount.Sling,false),"empty alternate");
  Check(!l.Hide(Mount.Back,default,pistol,Mount.Holster,false),"pistol with primary");
  Check(l.Hide(Mount.Extra,default,original,Mount.Sling,false),"separate clone");
  Check(!l.Hide(Mount.Extra,default,original,Mount.Sling,true),"stowed clone");
  Check(!l.Hide(Mount.Extra,default,pistol,Mount.Holster,false),"sidearm");
  l.back=other;
  Check(!l.Hide(Mount.Extra,default,original,Mount.Sling,false),"same second gun");
  Expect(original,Mount.Sling,Match.Source);
  Expect(new Key("real-b","MP133",Mount.Back),Mount.Back,Match.Source);
  Expect(new Key("clone-b","MP133",Mount.Sling),Mount.Back,Match.Instance);
  Expect(new Key("real-b","MP133"),Mount.None,Match.None);
  Expect(default,Mount.None,Match.None);
  Check(!l.Hide(Mount.Back,default,original,Mount.Sling,false),"second gun");
  l.back=new Key("different","rifle");
  Expect(new Key("real-b","rifle"),Mount.Back,Match.UniqueTemplate);
  l.sling=default;
  Expect(default,Mount.Back,Match.SinglePrimary);
  l.complete=false;
  Expect(default,Mount.None,Match.None);
  Expect(new Key("real-b","rifle"),Mount.None,Match.None);
  Expect(l.back,Mount.Back,Match.Instance);
  Debug.Log("LOADOUT PASS clone, source, pistol, empty mount, dual, stow, unknown, incomplete");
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
   var camera=new GameObject("Menu").AddComponent<Camera>();camera.enabled=false;
   var other=new GameObject("Other").AddComponent<Camera>();other.enabled=false;
   var spine=Host("Spine3");
   var chest=new GameObject("Base HumanRibcage").transform;chest.SetParent(spine,false);
   var held=new GameObject("Shotgun").transform;held.SetParent(chest,false);
   var gun=GameObject.CreatePrimitive(PrimitiveType.Cube);gun.name=held.name;
   var mount=new GameObject("Back").transform;mount.SetParent(spine,false);
   mount.localPosition=new Vector3(.2f,.06f,-.2f);gun.transform.SetParent(mount,false);
   var renderer=gun.GetComponent<Renderer>();
   Check(PreviewWeapons.ExtraRoot(root.transform,held,gun.transform,gun,gun),"separate root");
   Check(!PreviewWeapons.ExtraRoot(root.transform,held,gun.transform,gun,held.gameObject),"same name, wrong asset");
   Check(!PreviewWeapons.ExtraRoot(root.transform,held,chest,gun,gun),"parent is protected");
   Check(!PreviewWeapons.ExtraRoot(root.transform,held,other.transform,gun,gun),"other actor");
   Check(!PreviewWeapons.ExtraRoot(root.transform,held,held,gun,gun),"hand itself");
   var ids=new PreviewWeapons();ids.Record(held,new Key("hand1","MP133",Mount.Sling));
   var gear=new PreviewWeapons.Loadout{sling=new Key("one","MP133"),back=new Key("two","MP133"),complete=true};
   bool Hide(string slot,bool stowed=false){
    var key=ids.InHand(held);
    var place=slot=="one"?Mount.Sling:slot=="two"?Mount.Back:Mount.None;
    return gear.Hide(place,gear.At(place),key,gear.Resolve(key,false,out _),stowed);
   }
   Check(Hide("one")&&!Hide("two")&&!Hide("one",true)&&!Hide(null),"identity");
   using(var fit=new WearableFit(rig,Vector3.one)){
    var driver=fit.AnchorFor(mount);var socket=fit.Socket(driver,WearableFit.Region.Torso);
    Check(driver&&socket&&socket.IsChildOf(rig.Model.transform),"no back joint");
    using(var view=new CarriedVisual(gun.transform,driver,socket)){
     float scale=ArmSize.DisplayFactor(rig.ArmRatio,1,p.ik);
     for(int step=0;step<10;step++){
      spine.localRotation*=Quaternion.Euler(2,3,1);rig.UpdatePose();
      var old=gun.transform.position;
      var want=socket.TransformPoint(driver.InverseTransformPoint(old));
      view.Apply(camera,Hide("one"),true,scale,held);
      Check(renderer.forceRenderingOff,"duplicate visible");
      view.Restore(other);Check(renderer.forceRenderingOff,"other camera");
      view.Restore(camera);Check(!renderer.forceRenderingOff,"duplicate leaked");
      view.Apply(camera,Hide("two"),true,scale,held);
      Check(!renderer.forceRenderingOff&&Vector3.Distance(want,gun.transform.position)<.0001f&&gun.transform.localScale==Vector3.one*scale,"second");
      view.Restore(camera);
      Check(Vector3.Distance(gun.transform.position,old)<.0001f&&gun.transform.localScale==Vector3.one,"recovery");
     }
     ids.Record(held,new Key("hand2","MP133",Mount.Back));Check(!Hide("one")&&Hide("two"),"reuse");
     held.SetParent(spine,false);Check(!Hide("two"),"parent");
     ids.Record(held,default);Check(!Hide("two"),"empty");
     renderer.forceRenderingOff=true;view.Apply(camera,true,true,scale,held);view.Restore(camera);
     Check(renderer.forceRenderingOff,"foreign flag");
     Debug.Log($"WEAPON {id} ratio={scale:F3} driver={driver.name} duplicate/second/stow/pool/restore PASS");
    }
   }
   Object.DestroyImmediate(camera.gameObject);Object.DestroyImmediate(other.gameObject);

  }
  foreach(var part in parts)Object.DestroyImmediate(part.gameObject);
  Object.DestroyImmediate(root);
  foreach(var source in sources)source.Unload(true);
  pack.Unload(true);
 }
}
