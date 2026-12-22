#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;
namespace CharacterBridge {
public static class GripCheck {
 public static void Run(){
  int hits=0;
  foreach(string dir in Directory.GetDirectories(Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods"),"Volcano-*")){
   string id=Path.GetFileName(dir).Substring(8);
   if(File.Exists(Path.Combine(dir,"bundles/characterbridge",id.ToLowerInvariant()+".bundle"))){Check(id);hits++;}
  }
  if(hits==0)throw new Exception("No grip tests");
  Debug.Log("GRIP PASS "+hits);
 }
 static void Check(string id){
  string root=Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods/Volcano-"+id+"/bundles");
  var pack=AssetBundle.LoadFromFile(Path.Combine(root,"characterbridge",id.ToLowerInvariant()+".bundle"));
  var hands=AssetBundle.LoadFromFile(Path.Combine(root,"volcano_"+id.ToLowerInvariant(),"hands.bundle"));
  var sm=hands.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
  var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
  var avatar=pack.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
  var names=File.ReadAllLines("../Author/hand.paths");
  var host=new GameObject("Host");
  var shell=host.AddComponent<SkinnedMeshRenderer>();
  var mesh=sm.sharedMesh;var binds=mesh.bindposes;
  var bones=names.Select(n=>new GameObject(n.Split('/').Last()).transform).ToArray();
  Debug.Log($"GRIP {id} names={names.Length} binds={binds.Length} shapes={mesh.blendShapeCount}");
  for(int i=0;i<bones.Length;i++){
   var m=binds[i].inverse;
   bones[i].SetParent(host.transform,false);
   bones[i].SetPositionAndRotation(m.GetColumn(3),m.rotation);
  }
  for(int i=0;i<names.Length;i++){
   int k=Array.IndexOf(names,names[i].Substring(0,names[i].LastIndexOf('/')));
   if(k>=0)bones[i].SetParent(bones[k],true);
  }
  shell.sharedMesh=mesh;shell.bones=bones;shell.rootBone=bones[0];
  var settings=new HandValues();
  var pose=FirstPersonHands.TryCreate(shell,avatar,p,settings)??FirstPersonHands.Recover(shell,avatar,p,settings);
  if(!(pose is FirstPersonHands.Binding b)){
   Debug.Log("GRIP not a built-in binding "+id);
   Object.DestroyImmediate(host);hands.Unload(true);pack.Unload(true);return;
  }
  float last=1;
  b.ContactQuality=MotionContacts.Quality.High;
  var initial=bones.Select(x=>x.localRotation).ToArray();
  foreach(float strength in new[]{0f,1f,1.5f,2f,2.5f}){
   float total=0,center=0;int samples=0;
   for(int j=0;j<=8;j++){
    for(int k=0;k<names.Length;k++)if(bones[k].name.Contains("Digit"))
      bones[k].localRotation=initial[k]*Quaternion.AngleAxis(j*6,Vector3.forward);
    b.Sample(strength);
    for(int h=0;h<2;h++){
     var result=b.Markers(h);
     center=Mathf.Max(center,Vector3.Distance(result.target,result.actual));
     foreach(string digit in new[]{"thumb","index","middle","ring","pinky"}){
      var n=b.joints[digit+"_03"+(h==0?"_l":"_r")];
      total+=Vector3.Distance(n.point,bones[n.index].position);samples++;
     }
    }
   }
   Debug.Log($"GRIP {id} strength={strength:F1} scale={b.Scale:F3} middle={center*1000:F3}mm fingertip={1000*total/samples:F2}mm");
   if(b.Scale<last||b.Scale>1.60001f||float.IsNaN(total)||float.IsInfinity(total)||strength==0&&b.Scale!=1)throw new Exception("scale "+id);
   last=b.Scale;
   if(center>.0001f)throw new Exception("palm drift");
  }
  b.Dispose();
  if(shell.sharedMesh!=mesh)throw new Exception("mesh not restored");
  Object.DestroyImmediate(host);hands.Unload(true);pack.Unload(true);
 }
}
}
#endif