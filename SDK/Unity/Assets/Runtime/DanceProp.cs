using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;
namespace CharacterBridge {
[Serializable] public sealed class DanceProp : IClipProp {
 public IPropRenderer CreateRenderer()=>new PropView();
 public string key,model,mount,source;
 public int[] parents;
 public string[] textures;
 public bool animated;
 [NonSerialized] public Mesh mesh;
 [NonSerialized] public Material material;
 [NonSerialized] public AnimationClip clip;
 public void Load(AssetBundle book){
#if CB_IL2CPP
  mesh=RigAssets.Load<Mesh>(book,"Mesh_"+model);
  material=RigAssets.Load<Material>(book,"Mat_"+model);
  if(animated)clip=RigAssets.Load<AnimationClip>(book,"Anim_"+key);
#else
  mesh=book.LoadAsset<Mesh>("Mesh_"+model);
  material=book.LoadAsset<Material>("Mat_"+model);
  if(animated)clip=book.LoadAsset<AnimationClip>("Anim_"+key);
#endif
  if(!mesh||!material||animated&&!clip||parents==null||parents.Length>256)
   throw new InvalidDataException("Missing prop resources "+key);
  for(int i=0;i<parents.Length;i++){
   int j=i,steps=0;
   while(j!=-1){
    if(j<0||j>=parents.Length||++steps>parents.Length)throw new InvalidDataException("Invalid prop hierarchy");
    j=parents[j];
   }
  }
 }
}
// Only create renderer and transform components. No exported scene scripts run.
public sealed class PropView : IPropRenderer {
 void IPropRenderer.Sample(IClipProp[] defs,Transform model,Transform pelvis,SkinnedMeshRenderer skin,float phase,float yaw)
  =>Sample((DanceProp[])defs,model,pelvis,skin,phase,yaw);
 sealed class Part {
  public GameObject root;
  public Renderer draw;
  public DanceProp data;
  public Transform grip,left,right;
  public Transform[] joints;
 }
 DanceProp[] current;
 readonly List<Part> parts=new List<Part>();
 static Transform Node(string name,Transform parent,int layer){
  var go=new GameObject(name){layer=layer};go.transform.SetParent(parent,false);return go.transform;
 }
 public void Sample(DanceProp[] defs,Transform model,Transform pelvis,SkinnedMeshRenderer skin,float phase,float yaw){
  if(current!=defs){
   Dispose();current=defs;
   if(defs==null)return;
   foreach(var d in defs){
    int layer=skin.gameObject.layer;
    var t=Node("CB.Prop."+d.key,model,layer);
    var origin=Node("origin",t,layer);
    var bones=new Transform[d.parents.Length];
    for(int j=0;j<bones.Length;j++)bones[j]=Node("j"+j,origin,layer);
    for(int j=0;j<bones.Length;j++)if(d.parents[j]>=0)bones[j].SetParent(bones[d.parents[j]],false);
    Renderer renderer;
    if(d.mesh.bindposeCount>0){
     var s=t.gameObject.AddComponent<SkinnedMeshRenderer>();
     s.sharedMesh=d.mesh;s.bones=bones;s.rootBone=t;s.localBounds=new Bounds(Vector3.zero,Vector3.one*6f);
     renderer=s;
    }else{
     var holder=bones.Length>0?bones[0]:origin;
     holder.gameObject.AddComponent<MeshFilter>().sharedMesh=d.mesh;renderer=holder.gameObject.AddComponent<MeshRenderer>();
    }
    renderer.sharedMaterial=d.material;
    var grip=d.mount.StartsWith("hand_",StringComparison.Ordinal)?Array.Find<Transform>(skin.bones,b=>b.name==d.mount):null;
    var part=new Part{root=t.gameObject,draw=renderer,data=d,grip=grip,joints=bones};
    if(d.mount=="hands"){
     Transform[] rig=skin.bones;
     part.left=Array.Find(rig,b=>b.name=="hand_l");
     part.right=Array.Find(rig,b=>b.name=="hand_r");
    }
    parts.Add(part);
   }
  }
  foreach(var p in parts){
   if(!p.root)continue;
   var t=p.root.transform;
   if(p.grip)t.SetPositionAndRotation(p.grip.position,p.grip.rotation);
   else t.SetPositionAndRotation(p.data.mount=="floor"?model.position:pelvis.position,Quaternion.AngleAxis(yaw,Vector3.up));
   p.draw.gameObject.layer=skin.gameObject.layer;
   p.draw.enabled=skin.enabled;
   p.draw.forceRenderingOff=skin.forceRenderingOff;
   if(p.data.clip)p.data.clip.SampleAnimation(p.root,Mathf.Min(phase,p.data.clip.length));
   if(p.left&&p.right&&p.joints.Length>9){
    var a=p.joints[9].position;var b=p.joints[8].position;
    var delta=p.right.position-p.left.position;
    if((b-a).sqrMagnitude>.001f&&delta.sqrMagnitude>.001f)
     t.rotation=Quaternion.FromToRotation(b-a,delta)*t.rotation;
    t.position+=.5f*(p.left.position+p.right.position-p.joints[8].position-p.joints[9].position);
   }
  }
 }
 public void Dispose(){
  foreach(var p in parts)if(p.root){p.root.SetActive(false);if(Application.isPlaying)Object.Destroy(p.root);else Object.DestroyImmediate(p.root);}
  current=null;parts.Clear();
 }
}
}
