using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using com.volcano.characterbridge;

// This runs only in the authoring project. Runtime reads the model descriptor.
public static class UpperContactBake {
 public static void Apply(Profile source,Profile output,SkinnedMeshRenderer skin,EquipmentProfile fit){
  var spec=source.upperContact;
  bool automatic=spec==null||spec.version==0;
  if(automatic)spec=Estimate(source,skin,fit);
  if(spec==null||spec.version==-1){output.upperContact=null;return;}
  var mesh=skin.sharedMesh;
  bool Has(string n)=>Array.Exists(skin.bones,b=>b&&b.name==n);
  if(!spec.Valid(mesh)||!Has(spec.frame)||(!string.IsNullOrEmpty(spec.left)&&!Has(spec.left))||
    (!string.IsNullOrEmpty(spec.right)&&!Has(spec.right))||!spec.Bake(source,skin,mesh)){
   if(!automatic)throw new InvalidOperationException("Check upperContact geometry, bones and material slots for "+source.id);
   Debug.LogWarning("Upper contact skipped for "+source.id);
   output.upperContact=null;return;
  }
  output.upperContact=spec;EditorUtility.SetDirty(mesh);
  Debug.Log("Upper contact "+source.id+" automatic="+automatic+" slots="+string.Join(",",spec.slots));
 }
 static UpperContactProfile Estimate(Profile p,SkinnedMeshRenderer s,EquipmentProfile fit){
  var mesh=s.sharedMesh;
  if(!mesh.isReadable||mesh.vertexCount>350000||!fit.Valid(p.id,mesh.vertexCount)||p.scale<=0)return null;
  var bones=s.bones;
  var refBone=Array.Find(bones,b=>b&&b.name=="spine_05")??Array.Find(bones,b=>b&&b.name=="spine_03");
  if(!refBone)return null;
  var v=mesh.vertices;var w=mesh.boneWeights;
  if(w.Length!=v.Length)return null;
  var torso=EquipmentProfile.TorsoBones(p,bones);
  float h=.73f;
  float z=fit.Sample(fit.front,h);
  if(z<.045f)return null;
  float span=fit.halfSpan/p.scale;
  float radius=Mathf.Clamp(span*.60f,.035f,.12f);
  Vector3 center=fit.Center(h)/p.scale;
  var cfg=new UpperContactProfile{version=1,vertices=v.Length,frame=refBone.name,
    halfWidth=span*.51f,height=center.y,front=center.z+z/p.scale-radius,radius=radius,
    depth=radius*.32f,armRadius=Mathf.Clamp(span*.385f,.022f,.065f)};
  var slots=new List<int>();var visited=new int[v.Length];
  for(int slot=0;slot<mesh.subMeshCount;slot++){
   if(mesh.GetTopology(slot)!=MeshTopology.Triangles)continue;
   int l=0,r=0;
   foreach(int i in mesh.GetTriangles(slot)){
    if(visited[i]==slot+1||!torso[w[i].boneIndex0])continue;
    visited[i]=slot+1;
    Vector3 u=(v[i]-cfg.Center(v[i].x<0?0:1))/radius;
    if(u.z<0||u.z>1.32f||Mathf.Abs(u.x)>1||Mathf.Abs(u.y)>1)continue;
    if(v[i].x<0)l++;else r++;
   }
   if(l>=8&&r>=8)slots.Add(slot);
  }
  if(slots.Count==0)return null;
  cfg.slots=slots.ToArray();
  // Sample the outer forearm in six slices. Ignore hand and head descendants.
  var bins=new List<float>[6];
  for(int i=0;i<bins.Length;i++)bins[i]=new List<float>();
  var bind=mesh.bindposes;
  foreach(string suffix in new[]{"l","r"}){
   int a=Array.FindIndex(bones,b=>b&&b.name=="lowerarm_"+suffix);
   int b=Array.FindIndex(bones,t=>t&&t.name=="hand_"+suffix);
   if(a<0||b<0)continue;
   var axis=(Vector3)bind[b].inverse.GetColumn(3)-(Vector3)bind[a].inverse.GetColumn(3);
   if(axis.sqrMagnitude<.001f)continue;
   var origin=(Vector3)bind[a].inverse.GetColumn(3);
   bool[] onArm=Array.ConvertAll(bones,t=>t&&t.IsChildOf(bones[a])&&!t.IsChildOf(bones[b]));
   for(int i=0;i<v.Length;i++){
    if(!onArm[w[i].boneIndex0])continue;
    var diff=v[i]-origin;float along=Vector3.Dot(diff,axis)/axis.sqrMagnitude;
    if(along<-.1f||along>1.1f)continue;
    float d=(diff-axis*along).magnitude;
    if(d<.145f)bins[Mathf.Clamp(Mathf.RoundToInt(along*5),0,5)].Add(d);
   }
  }
  var widths=new float[bins.Length];
  for(int i=0;i<bins.Length;i++){
   var bin=bins[i];bin.Sort();
   widths[i]=Mathf.Max(cfg.Forearm(i/5f),bin.Count<12?0:bin[(int)(bin.Count*.94f)]);
  }
  cfg.sleeve=widths;
  return cfg;
 }
}
