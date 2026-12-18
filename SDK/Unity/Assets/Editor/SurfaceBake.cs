using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;

namespace CBEnvironment {
// Bind-pose only. Output uses original vertex IDs, so overlapping UV islands
// cannot overwrite one another. Never recalculate the source mesh normals.
internal static class SurfaceBake {
 const int Rays=24;
 const float Radius=.09f,MaxDepth=.15f,Offset=.00065f;
 internal sealed class Data {
  public Vector4[] bent,normal;
  public float[] thickness;
 }
 public static Data Compute(Mesh m,float[] near=null,bool[] face=null,int fringe=0){
  var pos=m.vertices;var normals=m.normals;int n=pos.Length;
  if(n==0||normals.Length!=n)throw new InvalidDataException("Normals required: "+m.name);
  var smooth=new Dictionary<Vector3Int,Vector3>();
  var curve=new float[n];var degree=new int[n];
  Vector3Int Key(int i)=>Vector3Int.RoundToInt(pos[i]*100000);
  for(int i=0;i<n;i++){
   var k=Key(i);smooth.TryGetValue(k,out var v);smooth[k]=v+normals[i].normalized;
  }
  void Edge(int a,int b){
   float v=1-Mathf.Clamp(Vector3.Dot(normals[a].normalized,normals[b].normalized),-1,1);
   curve[a]+=v;curve[b]+=v;degree[a]++;degree[b]++;
  }
  var triangles=m.triangles;
  for(int j=0;j<triangles.Length;j+=3){
   int a=triangles[j],b=triangles[j+1],c=triangles[j+2];Edge(a,b);Edge(b,c);Edge(c,a);
  }
  var data=new Data{bent=new Vector4[n],normal=new Vector4[n]};
  var depths=new float[n];
  var before=Physics.queriesHitBackfaces;
  var scene=EditorSceneManager.NewPreviewScene();
  try{
   var go=new GameObject("Isolated occluder");SceneManager.MoveGameObjectToScene(go,scene);
   var col=go.AddComponent<MeshCollider>();col.sharedMesh=m;
   Physics.queriesHitBackfaces=true;
   int hits=0;
   for(int i=0;i<n;i++){
    var N=normals[i].normalized;if(N.sqrMagnitude<.5f)N=Vector3.up;
    var T=Vector3.Cross(N,Mathf.Abs(N.y)<.98f?Vector3.up:Vector3.right).normalized;
    var B=Vector3.Cross(N,T);var sum=Vector3.zero;float ao=0;
    Vector3 origin=pos[i]+Offset*N;
    for(int j=0;j<Rays;j++){
     float t=(j+.5f)/Rays,r=Mathf.Sqrt(t),a=2.3999632f*j;
     var dir=T*(r*Mathf.Cos(a))+B*(r*Mathf.Sin(a))+N*Mathf.Sqrt(1-t);
     float visibility=1;
     if(col.Raycast(new Ray(origin,dir),out RaycastHit hit,Radius)){
      visibility=Mathf.SmoothStep(0,1,hit.distance/Radius);hits++;
      if(near!=null){
       bool skin=face[i];
       if(!skin||hit.triangleIndex<fringe&&hit.triangleIndex>=0)
        near[i]+=(1-Mathf.SmoothStep(0,1,hit.distance/(skin?.046f:.027f)))/Rays;
      }
     }
     ao+=visibility;sum+=visibility*dir;
    }
    var bent=sum.sqrMagnitude>1e-7f?sum.normalized:N;
    var sn=smooth[Key(i)].normalized;if(sn.sqrMagnitude<.5f)sn=N;
    data.bent[i]=new Vector4(bent.x,bent.y,bent.z,ao/Rays);
    data.normal[i]=new Vector4(sn.x,sn.y,sn.z,Mathf.Clamp01(curve[i]/Mathf.Max(1,degree[i])));
    // Local first-hit chord, not a physical fibre depth. Zero means no hit.
    depths[i]=col.Raycast(new Ray(pos[i]-N*Offset,-N),out RaycastHit depth,MaxDepth-Offset)?depth.distance+Offset:0;
   }
   if(hits==0&&n>500&&near==null)throw new Exception("No occlusion hits, verify mesh collider");
   data.thickness=depths;
   Debug.Log($"BAKE {m.name} vertices={n} hits={hits} depth={depths.Count(x=>x>0)}");
   return data;
  }finally{
   Physics.queriesHitBackfaces=before;
   EditorSceneManager.ClosePreviewScene(scene);
  }
 }
 internal static void Export(Mesh mesh,string file){
  var d=Compute(mesh);
  using(var writer=new BinaryWriter(File.Create(file+".cbsurface"))){
   writer.Write(0x31534243);writer.Write(mesh.vertexCount);
   for(int i=0;i<mesh.vertexCount;i++){
    var a=d.bent[i];var b=d.normal[i];
    writer.Write(a.x);writer.Write(a.y);writer.Write(a.z);writer.Write(a.w);
    writer.Write(b.x);writer.Write(b.y);writer.Write(b.z);writer.Write(b.w);writer.Write(d.thickness[i]);
   }
  }
 }
 [MenuItem("Tools/CharacterBridge/Environment Lab/Bake selected mesh copy")]
 static void BakeCopy(){
  var m=Selection.activeObject as Mesh;
  if(!m&&Selection.activeGameObject)m=Selection.activeGameObject.GetComponentInChildren<SkinnedMeshRenderer>(true)?.sharedMesh;
  if(!m||!m.isReadable)throw new Exception("Select a readable Mesh or skinned avatar.");
  for(int i=5;i<=7;i++)if(m.HasVertexAttribute((UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0+i)))
   throw new Exception("UV6-8 already in use. Export a sidecar instead.");
  var path=EditorUtility.SaveFilePanelInProject("Save separate mesh","SurfaceCopy","asset","Select a new file");
  if(string.IsNullOrEmpty(path))return;
  if(File.Exists(path))throw new IOException("Choose a new file");
  var d=Compute(m);var clone=Object.Instantiate(m);
  clone.SetUVs(5,d.bent.ToList());clone.SetUVs(6,d.normal.ToList());
  clone.SetUVs(7,d.thickness.Select(v=>new Vector2(v,v>0?1:0)).ToList());
  AssetDatabase.CreateAsset(clone,path);AssetDatabase.SaveAssets();
  Selection.activeObject=clone;
 }
}
}
