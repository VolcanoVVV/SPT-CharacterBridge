using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CharacterBridge {
// Keep native transforms as read-only inputs. Never replace the animated Transform array.
// An ordinary EFT mesh is retained when the local extension is absent.
internal static class DaniyaHands {
 internal sealed class Binding : FirstPersonPose,FirstPersonContacts {
  public MotionContacts.Quality ContactQuality {get;set;}
  readonly List<Cuff> cuffs=new List<Cuff>();
  // The arms-only mesh has no cloth hierarchy. Generate four smooth rim
  // deformations per side on the private copy and evaluate them analytically.
  sealed class Cuff {
   readonly Node wrist,fore;
   readonly Node[] probes;
   readonly Vector3 axis;
   readonly float[,] clearance=new float[4,5];
   readonly Vector3[] basis=new Vector3[4];
   readonly int[] shapes=new int[4];
   public Cuff(Binding driver,string side,Vector3[] rest,int[] fabric,Vector3[] delta){
    Node Joint(string id)=>driver.joints[id+side];
    wrist=Joint("hand");fore=Joint("lowerarm");
    probes=new[]{Joint("middle_01"),Joint("index_01"),Joint("pinky_01"),Joint("thumb_02"),Joint("middle_02")};
    axis=(wrist.origin-fore.origin).normalized;
    basis[0]=Vector3.Cross(axis,Vector3.up).normalized;basis[1]=Vector3.Cross(axis,basis[0]);
    basis[2]=-basis[0];basis[3]=-basis[1];
    // The thumb is already near the open cuff in the bind pose. Preserve this
    // deliberate overlap and respond only to additional inward hand rotation.
    Vector3 BindPoint(Node n)=>n==wrist?Vector3.zero:
      BindPoint(n.parent)+n.parent.align*(n.origin-n.parent.origin);
    for(int k=0;k<4;k++){
     for(int j=0;j<probes.Length;j++){
      var restOffset=Quaternion.Inverse(fore.align)*BindPoint(probes[j]);
      clearance[k,j]=Mathf.Max(.050f-(j==0?.028f:.015f),Vector3.Dot(restOffset,basis[k])+.001f);
     }
     Array.Clear(delta,0,delta.Length);
     foreach(int i in fabric){
      var p=rest[i]-wrist.origin;float u=Vector3.Dot(p,axis);
      if(u<-.092f||u>.06f||p.sqrMagnitude>.023f)continue;
      var d=Vector3.ProjectOnPlane(p,axis).normalized;
      float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.092f,-.006f,u));
      delta[i]=(d*.022f-axis*.011f)*weight*Mathf.Max(0,Vector3.Dot(d,basis[k]));
     }
     shapes[k]=driver.renderMesh.blendShapeCount;
#if CB_IL2CPP
     driver.renderMesh.AddBlendShapeFrame("Cuff"+side+k,100,delta,Empty,Empty);
#else
     driver.renderMesh.AddBlendShapeFrame("Cuff"+side+k,100,delta,null,null);
#endif
    }
   }
   public void Apply(SkinnedMeshRenderer target,float scale,MotionContacts.Quality quality){
    var inv=Quaternion.Inverse(fore.rotation);
    for(int k=0;k<4;k++){
     float weight=0;
     int count=quality==MotionContacts.Quality.Legacy?0:quality==MotionContacts.Quality.Low?1:quality==MotionContacts.Quality.Medium?3:5;
     for(int j=0;j<count;j++){
      var q=inv*(probes[j].point-wrist.point)/scale;
      float u=Vector3.Dot(q,axis);
      float gap=Vector3.Dot(q,basis[k])-clearance[k,j];
      float contact=Mathf.InverseLerp(.065f,.032f,u)*Mathf.InverseLerp(-.085f,-.025f,u);
      weight=Mathf.Max(weight,contact*Mathf.Clamp01(gap/.022f));
     }
     if(Mathf.Abs(target.GetBlendShapeWeight(shapes[k])-100*weight)>.001f)
      target.SetBlendShapeWeight(shapes[k],100*weight);
    }
   }
  }
  void CreateCuffs(){
   if(!renderMesh.isReadable||renderMesh.subMeshCount!=5)return;
   Vector3[] v=renderMesh.vertices;
#if CB_IL2CPP
   // Writes through an implicit managed-to-native array conversion would be lost.
   var native=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(v.Length);
   renderMesh.GetBlendShapeFrameVertices(shape,0,native,Empty,Empty);
   Vector3[] d=native;
#else
   var d=new Vector3[v.Length];
   renderMesh.GetBlendShapeFrameVertices(shape,0,d,null,null);
#endif
   for(int i=0;i<v.Length;i++)v[i]+=d[i];
   var fabric=renderMesh.GetTriangles(0);
   foreach(string side in new[]{"_l","_r"})cuffs.Add(new Cuff(this,side,v,fabric,d));
  }

  public float Scale {get;private set;}=1;
  readonly float automatic;
  readonly float baseScale;
  float nextCheck;
  bool detached;
  internal sealed class Palm {
   internal Node wrist;
   internal Node[] fingers;
   internal Vector3 localCenter;
   internal Vector3 Target(Transform[] drivers){
    var p=Vector3.zero;
    foreach(var finger in fingers)p+=drivers[finger.index].position;
    return Vector3.Lerp(drivers[wrist.index].position,p/fingers.Length,.84f);
   }
  }
  internal readonly List<Palm> palms=new List<Palm>();
  public void Sample(float strength){
   if(Time.unscaledTime>=nextCheck){
    nextCheck=Time.unscaledTime+.35f;
    if(!Owns()){detached=true;return;}
   }
   // Keep the entire F12 range responsive even for large automatic corrections.
   Scale=strength<=1?Mathf.Lerp(1,automatic,strength):
    Mathf.Lerp(automatic,Mathf.Min(1.6f,1+(automatic-1)*ArmSize.MaxStrength),
     Mathf.InverseLerp(1,ArmSize.MaxStrength,strength));
   Pose();
  }
  internal readonly SkinnedMeshRenderer skin;
  readonly Mesh mesh;
  readonly Transform[] host;
  readonly Mesh renderMesh;
#if CB_IL2CPP
  static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> Empty=new(0);
  readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Matrix4x4> matrices;
#else
  readonly Matrix4x4[] matrices;
#endif
  readonly int shape;
  readonly float oldWeight;
  readonly List<Node> order=new List<Node>();
  bool poseSeen,reported;
  Vector3 firstWrist;
  Quaternion firstFinger;
  readonly Vector3[] bindP;
  readonly Quaternion[] bindQ;
  internal readonly Dictionary<string,Node> joints=new Dictionary<string,Node>();
  internal sealed class Node {
   public int index;
   public Node parent;
   public bool reverse;
   public Vector3 origin,point;
   public Quaternion align,rotation;
  }
  public bool Valid=>!detached&&skin&&renderMesh&&skin.sharedMesh==renderMesh&&Array.TrueForAll(host,b=>b);
  public bool Owns()=>Valid&&skin.bones.SequenceEqual(host);
  public Binding(SkinnedMeshRenderer sm,SkinnedMeshRenderer avatar,Profile profile){
   baseScale=profile.scale;
   var rest=new Dictionary<string,Vector3>();
   var transforms=avatar.bones;var source=avatar.sharedMesh.bindposes;
   for(int k=0;k<source.Length;k++)rest[transforms[k].name]=source[k].inverse.GetColumn(3);
   var names=profile.joints.ToDictionary(j=>j.source,j=>j.driver);
   float sum=0;int count=0;
   skin=sm;mesh=skin.sharedMesh;host=sm.bones;shape=mesh.GetBlendShapeIndex("PMX_Rest");
   if(shape<0||host.Length!=mesh.bindposes.Length)throw new Exception("Missing rest surface");
   oldWeight=sm.GetBlendShapeWeight(shape);
   var bind=mesh.bindposes.Select(m=>m.inverse).ToArray();
   bindP=bind.Select(m=>(Vector3)m.GetColumn(3)).ToArray();
   bindQ=bind.Select(m=>m.rotation).ToArray();
   var index=host.Select((t,i)=>(t.name,i)).ToDictionary(t=>t.name,t=>t.i);
   foreach(var side in new[]{"_l","_r"}){
    int I(string key)=>index[names[key+side]];
    Vector3 H(string k)=>bindP[I(k)];
    Vector3 M(string k)=>rest[k+side];
    Quaternion Frame(Func<string,Vector3> p)=>Quaternion.LookRotation(
      p("middle_01")-p("hand"),p("index_01")-p("pinky_01"));
    var palm=Frame(H)*Quaternion.Inverse(Frame(M));
    Quaternion Along(string a,string b)=>Quaternion.FromToRotation(palm*(M(b)-M(a)),H(b)-H(a))*palm;
    Node Add(string k,Node parent,Quaternion q,bool reverse=false){
     var node=new Node{index=I(k),parent=parent,origin=M(k),align=q,reverse=reverse};
     order.Add(node);joints.Add(k+side,node);return node;
    }
    var wrist=Add("hand",null,palm);
    var fore=Add("lowerarm",wrist,Along("lowerarm","hand"),true);
    Add("upperarm",fore,Along("upperarm","lowerarm"),true);
    foreach(var digit in new[]{"thumb","index","middle","ring","pinky"}){
     string a=digit+"_01",b=digit+"_02",c=digit+"_03";
     var p=Add(a,wrist,Along(a,b));var q=Along(b,c);
     Add(c,Add(b,p,q),q);
    }
    var roots=new[]{"index_01","middle_01","ring_01","pinky_01"};
    var center=Vector3.zero;
    foreach(var key in roots){
     center+=M(key);
     var reach=Vector3.Distance(M("hand"),M(key))*baseScale;
     if(reach>.001f){sum+=Vector3.Distance(H("hand"),H(key))/reach;count++;}
    }
    var width=Vector3.Distance(M("index_01"),M("pinky_01"))*baseScale;
    if(width>.001f){sum+=2*Vector3.Distance(H("index_01"),H("pinky_01"))/width;count+=2;}
    palms.Add(new Palm{wrist=wrist,fingers=roots.Select(k=>joints[k+side]).ToArray(),
     localCenter=(center/roots.Length-M("hand"))*.84f});
   }
   if(count!=12)throw new Exception("Missing palm landmarks");
   // The sleeve follows the same scale. Blend palm and forearm fits so the
   // automatic point leaves travel for the strength slider, even on tiny rigs.
   float sleeve=0;
   foreach(var side in new[]{"_l","_r"}){
    var a=joints["lowerarm"+side];var w=joints["hand"+side];
    sleeve+=.5f*Vector3.Distance(bindP[a.index],bindP[w.index])/
      Mathf.Max(.001f,baseScale*Vector3.Distance(a.origin,w.origin));
   }
   automatic=Mathf.Clamp(Mathf.Lerp(sleeve,sum/count,.54f),1f,1.48f);
   matrices=mesh.bindposes;
   renderMesh=Object.Instantiate(mesh);
   renderMesh.name=mesh.name;
   renderMesh.hideFlags=HideFlags.HideAndDontSave;
   renderMesh.MarkDynamic();
   try{
    CreateCuffs();
    skin.sharedMesh=renderMesh;
    Sample(0);
    skin.SetBlendShapeWeight(shape,100);
   }catch{Dispose();throw;}
  }
  public void Pose(){
   float size=baseScale*Scale;
   foreach(var palm in palms){
    var w=palm.wrist;
    w.rotation=host[w.index].rotation*Quaternion.Inverse(bindQ[w.index])*w.align;
    w.point=palm.Target(host)-w.rotation*(palm.localCenter*size);
   }
   foreach(var j in order){
    int i=j.index;
    j.rotation=host[i].rotation*Quaternion.Inverse(bindQ[i])*j.align;
    if(j.parent!=null)j.point=j.parent.point+
     (j.reverse?j.rotation:j.parent.rotation)*((j.origin-j.parent.origin)*size);
    // World animation stays on the native rig. Express the PMX pivot in its current local frame.
    var pivot=Matrix4x4.TRS(j.point-j.rotation*(j.origin*size),j.rotation,Vector3.one*size);
    matrices[i]=host[i].worldToLocalMatrix*pivot;
   }
   renderMesh.bindposes=matrices;
   foreach(var c in cuffs)c.Apply(skin,size,ContactQuality);
   if(!reported){
    var wrist=joints["hand_l"];
    var finger=joints["index_02_l"];
    var local=Quaternion.Inverse(wrist.rotation)*finger.rotation;
    if(!poseSeen){firstWrist=wrist.point;firstFinger=local;poseSeen=true;}
    else if(Quaternion.Angle(local,firstFinger)>3){
     reported=true;
#if UNITY_6000_5_OR_NEWER || CB_IL2CPP
     var id=skin.GetEntityId();
#else
     var id=skin.GetInstanceID();
#endif
     Debug.Log($"Daniya native hand motion verified {id} fingerDelta={Quaternion.Angle(local,firstFinger):F1} wristDelta={(wrist.point-firstWrist).magnitude:F3}");
    }
   }
   if(skin.GetBlendShapeWeight(shape)!=100)skin.SetBlendShapeWeight(shape,100);
  }
  public void Dispose(){
   if(skin&&skin.sharedMesh==renderMesh){
    skin.sharedMesh=mesh;
    skin.SetBlendShapeWeight(shape,oldWeight);
   }
   if(renderMesh){if(Application.isPlaying)Object.Destroy(renderMesh);else Object.DestroyImmediate(renderMesh);}
  }
 }
}
}
