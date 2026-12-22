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
   if(File.Exists(Path.Combine(dir,"bundles/characterbridge",id.ToLowerInvariant()+".bundle"))){Check(dir,id);hits++;}
  }
  if(hits==0)throw new Exception("No grip tests");
  Debug.Log("GRIP PASS "+hits);
 }
 // Never fall back to an installed mod when testing a freshly packaged role.
 public static void Staged(){
  string id=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  string dir=Path.GetFullPath("../ServerStage/SPT_Runtime/user/mods/Volcano-"+id);
  string route=Check(dir,id,true);
  Debug.Log("GRIP PASS "+id+" "+route);
 }
 static string Check(string dir,string id,bool staged=false){
  string root=Path.Combine(dir,"bundles");
  AssetBundle pack=null,hands=null;
  var host=new GameObject("Host");
  try{
   pack=AssetBundle.LoadFromFile(Path.Combine(root,"characterbridge",id.ToLowerInvariant()+".bundle"));
   hands=AssetBundle.LoadFromFile(Path.Combine(root,"volcano_"+id.ToLowerInvariant(),"hands.bundle"));
   if(!pack||!hands)throw new InvalidDataException("Missing hand or display bundle "+id);
   if(staged){
    var data=new RigAssets(pack,id.ToLowerInvariant());
    void Compare(string file,string content){
     string path="Assets/Output/"+id+"/"+file+".json";
     if(content==null&&!File.Exists(path))return;
     if(content?.Replace("\r\n","\n")!=File.ReadAllText(path).Replace("\r\n","\n"))
      throw new InvalidDataException("Bundle metadata mismatch "+path);
    }
    Compare("CharacterProfile",data.ProfileJson);
    Compare("CharacterBridge",data.Descriptor);
    Compare("HandProfile",data.Hands);
    Debug.Log("RIG METADATA PASS "+id+" vertices="+data.Vertices);
   }
   return Exercise(host,id,pack,hands);
  }finally{
   Object.DestroyImmediate(host);
   if(hands)hands.Unload(true);
   if(pack)pack.Unload(true);
  }
 }
 static string Exercise(GameObject host,string id,AssetBundle pack,AssetBundle hands){
  var sm=hands.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
  var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
  var avatar=pack.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
  var names=File.ReadAllLines("../Author/hand.paths");

  var shell=host.AddComponent<SkinnedMeshRenderer>();
  var mesh=sm.sharedMesh;var binds=mesh.bindposes;
  if(mesh.name!=p.firstPerson||names.Length!=binds.Length||names.Length==0)throw new Exception("hand layout "+id);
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
  var initial=bones.Select(x=>x.localRotation).ToArray();
  var positions=bones.Select(x=>x.localPosition).ToArray();
  var scales=bones.Select(x=>x.localScale).ToArray();
  var digits=bones.Select(x=>x.name.Contains("Digit")).ToArray();
  if(digits.Count(x=>x)!=30)throw new Exception("expected 10 three-joint fingers");
  var vertices=mesh.vertices;
  int shape=mesh.GetBlendShapeIndex("PMX_Rest");
  if(shape>=0)shell.SetBlendShapeWeight(shape,17);
  string route=null;
  var bake=new Mesh();
  try{
   foreach(int hz in new[]{30,60,120}){
    var settings=new HandValues();
    using(var fit=ArmSkin.Bind(p,avatar,shell,settings,null,out var path)){
     if(route!=null&&route!=path||!fit.Valid||shape>=0&&path!="rest")throw new Exception("invalid binding "+id);
     route=path;
     var b=fit.Driver as FirstPersonHands.Binding;
     if(fit.Custom!=(b!=null))throw new Exception("unexpected driver");
     float last=1,center=0;Vector3[] open=null;int samples=0;
     foreach(float strength in new[]{0f,1f,1.5f,2f,2.5f}){
      float tips=0;int count=0;
      fit.ContactQuality=MotionContacts.Quality.High;
      for(int j=0;j<=hz;j++){
       // A deterministic one-second curl, with a second camera sample in the same frame.
       var bend=Quaternion.AngleAxis(48f*j/hz,Vector3.forward);
       for(int k=0;k<bones.Length;k++)if(digits[k])bones[k].localRotation=initial[k]*bend;
       fit.Set(strength);
       var current=shell.sharedMesh;
       if(!fit.Valid||fit.Set(strength)||shell.sharedMesh!=current||!fit.Valid)throw new Exception("unstable resample");
       if(j==0||j==hz){
        for(int k=0;k<bones.Length;k++){
         var expected=digits[k]?initial[k]*bend:initial[k];
         if(!positions[k].Equals(bones[k].localPosition)||!scales[k].Equals(bones[k].localScale)||
            !(Mathf.Abs(Quaternion.Dot(expected,bones[k].localRotation))>.999999f))
          throw new Exception("host bone changed "+bones[k].name);
        }
        shell.BakeMesh(bake);
        var points=bake.vertices;
        if(points.Length!=vertices.Length||points.Any(v=>!(v.sqrMagnitude<100)))throw new Exception("invalid hand vertices");
        if(j==0)open=points;
        else if(!points.Where((v,i)=>(v-open[i]).sqrMagnitude>1e-8f).Any())throw new Exception("static hand");
       }
       if(b==null)continue;
       for(int h=0;h<2;h++){
        var result=b.Markers(h);
        float error=Vector3.Distance(result.target,result.actual);
        if(!(error<=.0001f)||result.digits!=5)throw new Exception("palm drift or missing digit");
        center=Mathf.Max(center,error);
        foreach(string digit in new[]{"thumb","index","middle","ring","pinky"}){
         var n=b.joints[digit+"_03"+(h==0?"_l":"_r")];
         tips+=Vector3.Distance(n.point,bones[n.index].position);count++;
        }
       }
      }
      if(!(fit.Scale>=last&&fit.Scale<=1.60001f)||strength==0&&fit.Scale!=1||!(tips>=0&&tips<float.PositiveInfinity))throw new Exception("scale or tips "+id);
      if(b!=null&&count!=10*(hz+1))throw new Exception("incomplete grip samples");
      if(strength==2.5f&&shell.sharedMesh==mesh)throw new Exception("no private hand mesh");
      samples+=hz+1;last=fit.Scale;
      string contact=count>0?$"middle={center*1000:F4}mm fingertip={1000*tips/count:F2}mm":"host";
      Debug.Log($"GRIP {id} hz={hz} strength={strength:F1} scale={fit.Scale:F3} {contact}");
     }
     foreach(MotionContacts.Quality q in Enum.GetValues(typeof(MotionContacts.Quality))){
      fit.ContactQuality=q;fit.Set(1);
      if(!fit.Valid||b!=null&&!b.Owns())throw new Exception("lost binding "+q);
     }
     if(samples!=5*(hz+1))throw new Exception("incomplete motion");
     fit.Dispose();
     if(fit.Valid||fit.Set(1))throw new Exception("disposed binding");
    }
    if(shell.sharedMesh!=mesh||!shell.bones.SequenceEqual(bones)||!vertices.SequenceEqual(mesh.vertices)||
       !binds.SequenceEqual(mesh.bindposes)||shape>=0&&shell.GetBlendShapeWeight(shape)!=17)
     throw new Exception("host state not restored "+id);
   }
   var replacement=Object.Instantiate(mesh);
   try{
    using(var unmodified=new ArmSkin(shell,1f)){
     shell.sharedMesh=null;
     if(unmodified.Valid||unmodified.Set(1))throw new Exception("accepted missing mesh");
     shell.sharedMesh=mesh;
    }
    using(var fit=ArmSkin.Bind(p,avatar,shell,new HandValues(),null,out _)){
     fit.Set(1);shell.sharedMesh=replacement;
     if(fit.Valid||fit.Set(1))throw new Exception("retained foreign mesh");
    }
    if(shell.sharedMesh!=replacement)throw new Exception("replaced a foreign mesh");
   }finally{shell.sharedMesh=mesh;Object.DestroyImmediate(replacement);}
   return route;
  }finally{Object.DestroyImmediate(bake);}
 }
}
}
#endif
