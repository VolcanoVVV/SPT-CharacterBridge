using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using Region=com.volcano.characterbridge.WearableFit.Region;

namespace com.volcano.characterbridge {
// Coverage in a frontal bind-space grid. Erode the silhouette before permitting
// a triangle to disappear. Sparse straps and open fronts must remain open.
public sealed class ClothCoverage {
 const int W=48,H=60;
 readonly bool[] filled=new bool[W*H];
 readonly EquipmentProfile p;
 public ClothCoverage(EquipmentProfile p){this.p=p;}
 Vector2 Project(Vector3 v){
  float y=p.Height(v);var center=p.Center(y);
  return new Vector2((.5f+(v.x-center.x)/Mathf.Max(.1f,2.6f*p.halfSpan))*W,y*H);
 }
 public void Add(Vector3[] points,int[] tri){
  for(int i=0;i+2<tri.Length;i+=3){
   var a=points[tri[i]];var b=points[tri[i+1]];var c=points[tri[i+2]];
   var m=(a+b+c)/3;
   if(m.z<p.Center(p.Height(m)).z+.032f)continue;
   var u=Project(a);var v=Project(b);var w=Project(c);
   int x0=Math.Max(0,Mathf.FloorToInt(Mathf.Min(u.x,Mathf.Min(v.x,w.x))));
   int x1=Math.Min(W-1,Mathf.CeilToInt(Mathf.Max(u.x,Mathf.Max(v.x,w.x))));
   int y0=Math.Max(0,Mathf.FloorToInt(Mathf.Min(u.y,Mathf.Min(v.y,w.y))));
   int y1=Math.Min(H-1,Mathf.CeilToInt(Mathf.Max(u.y,Mathf.Max(v.y,w.y))));
   if(x1-x0>W/2||y1-y0>H/2)continue;
   var e=v-u;var f=w-u;float det=e.x*f.y-e.y*f.x;
   if(Mathf.Abs(det)<.00001f)continue;
   for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
    var d=new Vector2(x+.5f,y+.5f)-u;
    float j=(d.x*f.y-d.y*f.x)/det,k=(e.x*d.y-e.y*d.x)/det;
    if(j>=0&&k>=0&&j+k<=1)filled[y*W+x]=true;
   }
  }
 }
 public bool Covers(Vector3 point){
  if(p.Chest(point)<.5f)return false;
  var uv=Project(point);int x=Mathf.FloorToInt(uv.x),y=Mathf.FloorToInt(uv.y);
  if(x<2||x>=W-2||y<2||y>=H-2)return false;
  for(int i=-2;i<=2;i++)for(int j=-2;j<=2;j++)if(!filled[(y+i)*W+x+j])return false;
  return true;
 }
}
public static class OutfitGeometry {
 public const string Shape="CB_Equipment_Compress_v2";
 internal static void Free(Object o){if(o){if(Application.isPlaying)Object.Destroy(o);else Object.DestroyImmediate(o);}}
 public static bool CanRead(Mesh m)=>m&&m.isReadable&&m.vertexCount>0&&m.vertexCount<=350000;
 // The SDK completes this work offline. Legacy bundles use the same computation
 // over multiple frames; never call Unity mesh APIs from a background thread.
 internal sealed class Baker {
  readonly float scale;
  readonly EquipmentProfile profile;
  readonly Vector3[] delta;
  readonly BoneWeight[] weights;
  readonly bool[] ok;
  int index,affected;
  public readonly Mesh source;
  public Baker(Profile p,EquipmentProfile profile,SkinnedMeshRenderer skin,Mesh mesh){
   source=mesh;this.profile=profile;scale=p.scale;
   if(!CanRead(mesh)||!profile.Valid(p.id,mesh.vertexCount))return;
   weights=mesh.boneWeights;
   if(weights.Length!=mesh.vertexCount)return;
   delta=mesh.vertices;ok=EquipmentProfile.TorsoBones(p,skin.bones);
  }
  public bool Step(int budget){
   if(delta==null)return true;
   int end=Math.Min(delta.Length,index+budget);
   float low=profile.Center(.36f).y/scale,high=profile.Center(1.02f).y/scale;
   for(;index<end;index++){
    var v=delta[index];delta[index]=Vector3.zero;
    if(v.y<=low||v.y>=high||!ok[weights[index].boneIndex0])continue;
    var pos=v*scale;
    float mask=profile.Chest(pos);
    if(mask<=0)continue;
    float depth=pos.z-profile.Center(profile.Height(pos)).z;
    float push=Mathf.Min(.042f,Mathf.Max(0,depth-.048f)*.45f);
    delta[index].z=-push*mask/scale;
    if(push>.001f)affected++;
   }
   return index==delta.Length;
  }
  public bool Commit(Mesh mesh){
   if(affected<8)return false;
   mesh.AddBlendShapeFrame(Shape,100,delta,null,null);
   return true;
  }
 }
 // Only the Bridge-owned, non-scene avatar template may get a new neutral
 // channel. No source file, base vertex, existing morph or host mesh is edited.
 static int preparedFrame=-1;
 public static bool PrepareAvatar(Profile p,GameObject prefab,Mesh mesh){
  if(!prefab||prefab.scene.IsValid()||!CanRead(mesh))return false;
  if(mesh.GetBlendShapeIndex(Shape)>=0)return true;
  if(preparedFrame==Time.frameCount)return false;
  var template=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
  if(!template||template.sharedMesh!=mesh||Array.IndexOf(p.selectors,mesh.name)>=0||mesh.name==p.firstPerson)return false;
  preparedFrame=Time.frameCount;
  return Bake(p,EquipmentProfile.Get(p,template),template,mesh);
 }
 public static bool Bake(Profile p,EquipmentProfile profile,SkinnedMeshRenderer skin,Mesh mesh){
  if(mesh.GetBlendShapeIndex(Shape)>=0)return true;
  var job=new Baker(p,profile,skin,mesh);
  return job.Step(350000)&&job.Commit(mesh);
 }
 public static int Cut(Profile p,EquipmentProfile profile,Mesh mesh,SkinnedMeshRenderer skin,ClothCoverage coverage){
  if(!CanRead(mesh)||coverage==null)return 0;
  var v=mesh.vertices;var w=mesh.boneWeights;
  if(w.Length!=v.Length)return 0;
  var ok=EquipmentProfile.TorsoBones(p,skin.bones);var mask=new bool[v.Length];
  for(int i=0;i<v.Length;i++){
   v[i]*=p.scale;
   mask[i]=ok[w[i].boneIndex0]&&coverage.Covers(v[i]);
  }
  int removed=0;
  for(int s=0;s<mesh.subMeshCount;s++){
   if(mesh.GetTopology(s)!=MeshTopology.Triangles)continue;
   var indices=mesh.GetTriangles(s);int dst=0;
   for(int i=0;i<indices.Length;i+=3){
    int a=indices[i],b=indices[i+1],c=indices[i+2];
    if(mask[a]&&mask[b]&&mask[c]&&(v[a]-v[b]).sqrMagnitude<.0009f&&
       (v[b]-v[c]).sqrMagnitude<.0009f&&(v[c]-v[a]).sqrMagnitude<.0009f&&
       coverage.Covers((v[a]+v[b]+v[c])/3)){removed++;continue;}
    indices[dst++]=a;indices[dst++]=b;indices[dst++]=c;
   }
   if(dst!=indices.Length)mesh.SetTriangles(indices,0,dst,s,false);
  }
  return removed;
 }
 // Reconstruct the local-to-avatar transform from the garment's own bind poses.
 // The original shared mesh and all source joints remain untouched.
 internal static Mesh FitCloth(WearableFit fit,Mesh source,Transform[] bones,Region zone,out ClothCoverage coverage){
  coverage=null;
  if(!fit.Detailed||!WearableFit.Garment(zone)||!CanRead(source)||source.vertexCount>95000)return null;
  bool mask=fit.Settings["mask"]>=.5f;
  float strength=zone==Region.Armor?0:fit.Settings["conform"];
  if(!mask&&strength<=0)return null;
  var p=fit.Profile;
  if(p.halfSpan<.045f)return null;
  var v=source.vertices;var weights=source.boneWeights;var binds=source.bindposes;
  if(weights.Length!=v.Length||bones.Length!=binds.Length)return null;
  var maps=new Matrix4x4[bones.Length];var axis=new Vector3[bones.Length];
  int fallback=-1;float nearest=float.MaxValue;
  for(int i=0;i<bones.Length;i++){
   if(fit.AnchorFor(bones[i])!=bones[i])continue;
   var m=fit.BindMap(bones[i],zone)*binds[i];
   if(Mathf.Abs(m.determinant)<1e-7f)continue;
   maps[i]=m;axis[i]=m.inverse.MultiplyVector(Vector3.forward);
   var origin=fit.BindMap(bones[i],zone).MultiplyPoint3x4(Vector3.zero);
   float score=(origin-p.Center(.68f)).sqrMagnitude;
   if(score<nearest){nearest=score;fallback=i;}
  }
  if(fallback<0)return null;
  var points=mask?new Vector3[v.Length]:null;
  int moved=0;
  for(int i=0;i<v.Length;i++){
   var w=weights[i];
   int Resolve(int bone)=>axis[bone]==Vector3.zero?fallback:bone;
   int b=Resolve(w.boneIndex0);
   var point=maps[b].MultiplyPoint3x4(v[i])*w.weight0;var forward=axis[b]*w.weight0;
   void Add(int bone,float weight){
    if(weight<=0)return;
    int id=Resolve(bone);
    point+=maps[id].MultiplyPoint3x4(v[i])*weight;forward+=axis[id]*weight;
   }
   Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
   float y=p.Height(point),z=point.z-p.Center(y).z;
   float radius=p.Sample(p.front,y);
   // Apply a broad front-panel offset. Avoid dents in pouches, seams and straps.
   float shift=p.Chest(point)*Mathf.Clamp(radius-.093f,0,.024f)*strength*EquipmentProfile.Ramp(.008f,.04f,z);
   if(shift>.00005f){v[i]+=forward*shift;moved++;}
   if(mask)points[i]=point+Vector3.forward*shift;
  }
  if(mask){
   coverage=new ClothCoverage(p);
   for(int s=0;s<source.subMeshCount;s++)if(source.GetTopology(s)==MeshTopology.Triangles)
    coverage.Add(points,source.GetTriangles(s));
  }
  if(moved==0)return null;
  var mesh=Object.Instantiate(source);mesh.name=source.name;mesh.vertices=v;mesh.RecalculateBounds();
  return mesh;
 }
}
// Share the extra morph across simultaneous wearers of an older bundle.
// Masks depend on the equipped mesh and therefore always use a private copy.
public sealed class WearShape:IDisposable {
 sealed class Lease {public Mesh result;public int refs;}
 static readonly Dictionary<Mesh,Lease> leases=new Dictionary<Mesh,Lease>();
 readonly SkinnedMeshRenderer skin;
 readonly Mesh source;
 Mesh result;
 readonly Rig rig;
 static int lastWork=-1;
 // One slice across all actors per frame. Drop a job on disposal, equipment
 // removal or a source mesh change. Reuse an already completed shared result.
 public static bool Prepare(Rig rig,WearableFit fit){
  var skin=rig.Skin;var source=skin.sharedMesh;
  if(!fit.Detailed||!source||source.GetBlendShapeIndex(OutfitGeometry.Shape)>=0||
     !OutfitGeometry.CanRead(source)||rig.GearSource==source&&rig.GearMesh||leases.ContainsKey(source)){
   rig.GearJob=null;return true;
  }
  int frame=Time.frameCount;
  if(lastWork==frame)return false;
  lastWork=frame;
  if(rig.GearJob==null||rig.GearJob.source!=source){
   rig.GearJob=new OutfitGeometry.Baker(rig.P,fit.Profile,skin,source);
   return false;
  }
  if(!rig.GearJob.Step(8192))return false;
  var job=rig.GearJob;rig.GearJob=null;
  Release(rig);
  var copy=Object.Instantiate(source);
  try{copy.name=source.name;job.Commit(copy);}catch{OutfitGeometry.Free(copy);throw;}
  leases.Add(source,new Lease{result=copy,refs=1});
  rig.GearSource=source;rig.GearMesh=copy;
  return true;
 }
 internal static void Release(Rig r){
  r.GearJob=null;
  if(r.GearMesh&&leases.TryGetValue(r.GearSource,out var item)&&--item.refs==0){
   leases.Remove(r.GearSource);OutfitGeometry.Free(item.result);
  }
  r.GearMesh=null;r.GearSource=null;
 }
 int shape=-1;
 float original;
 public int Removed {get;private set;}
 public float Weight=>shape<0||!skin||skin.sharedMesh!=result?0:skin.GetBlendShapeWeight(shape);
 public WearShape(Rig rig,WearableFit fit,ClothCoverage coverage){
  this.rig=rig;skin=rig.Skin;source=skin.sharedMesh;
  if(!fit.Detailed||!source)return;
  try{
   if(source.GetBlendShapeIndex(OutfitGeometry.Shape)>=0)result=source;
   else if(OutfitGeometry.CanRead(source)){
    if(rig.GearSource!=source||!rig.GearMesh){
     Release(rig);
     if(!leases.TryGetValue(source,out var lease)){
      lease=new Lease{result=Object.Instantiate(source)};lease.result.name=source.name;
      try{OutfitGeometry.Bake(rig.P,fit.Profile,skin,lease.result);}
      catch{OutfitGeometry.Free(lease.result);throw;}
      leases.Add(source,lease);
     }
     lease.refs++;rig.GearMesh=lease.result;rig.GearSource=source;
    }
    result=rig.GearMesh;
   }
   if(!result)return;
   if(coverage!=null&&OutfitGeometry.CanRead(result)){
    result=Object.Instantiate(result);result.name=source.name;
    Removed=OutfitGeometry.Cut(rig.P,fit.Profile,result,skin,coverage);
   }
   if(result!=source)Assign(result);
   shape=result.GetBlendShapeIndex(OutfitGeometry.Shape);original=Weight;
  }catch{Dispose();throw;}
 }
 void Assign(Mesh mesh){
  int count=Math.Min(mesh.blendShapeCount,skin.sharedMesh.blendShapeCount);
  var weights=new float[count];
  for(int i=0;i<count;i++)weights[i]=skin.GetBlendShapeWeight(i);
  skin.sharedMesh=mesh;
  rig.GearPortrait?.UpdateInstanceMesh(skin);
  for(int i=0;i<count;i++)if(weights[i]!=0)skin.SetBlendShapeWeight(i,weights[i]);
 }
 public void Set(float value){
  if(shape<0||!skin||skin.sharedMesh!=result)return;
  float desired=Mathf.Clamp01(value)*100;
  if(Mathf.Abs(skin.GetBlendShapeWeight(shape)-desired)>.001f)skin.SetBlendShapeWeight(shape,desired);
 }
 public void Dispose(){
  if(!result)return;
  if(result&&skin&&skin.sharedMesh==result){
   if(shape>=0)skin.SetBlendShapeWeight(shape,original);
   if(source&&result!=source)Assign(source);
  }
  if(result!=source&&result!=rig.GearMesh)OutfitGeometry.Free(result);
  result=null;shape=-1;
 }
}
}
