using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using com.volcano.characterbridge;
using UnityEngine;
using CBEnvironment;
using R=CBEndfield.Region;

// Offline only. No additional vertex stream. Keep the face threshold in UV8.w
// everywhere except dedicated fibre vertices where the shader never uses it.
internal static class EF27Bake {
 internal sealed class Fields {
  public SurfaceBake.Data surface;
  public float[] contact,tip,endDistance;
  public bool[] hair;
 }
 internal static Fields Compute(Mesh mesh,CBStyleProfile profile,string input){
  var slots=profile.slots;
  if(mesh.subMeshCount!=slots.Length)throw new InvalidDataException("2.7 slots");
  var pmx=JsonUtility.FromJson<PmxPerformance>(File.ReadAllText(Path.Combine(input,"Performance.json")));
  var exclude=new HashSet<int>();
  foreach(var m in pmx.morphs)if(m.type==8)
   foreach(var row in m.materials)
    if(row.slot>=0&&row.op==0&&row.v[3]==0)exclude.Add(row.slot);
  int count=mesh.vertexCount;
  var pos=mesh.vertices;
  var face=new bool[count];var hair=new bool[count];var other=new bool[count];
  var parent=Enumerable.Range(0,count).ToArray();
  var adjacent=new List<int>[count];
  void Edge(int i,int j){
   (adjacent[i]??(adjacent[i]=new List<int>(6))).Add(j);
   (adjacent[j]??(adjacent[j]=new List<int>(6))).Add(i);
  }
  int Root(int a){
   while(parent[a]!=a){parent[a]=parent[parent[a]];a=parent[a];}return a;
  }
  void Join(int a,int b){
   a=Root(a);b=Root(b);if(a!=b)parent[Math.Max(a,b)]=Math.Min(a,b);
  }
  // Order hair triangles first so a face hit can be filtered in the same
  // ray query. Skip lashes, eyeballs, decals and switchable accessories.
  var triangles=new List<int>();var rest=new List<int>();
  for(int s=0;s<slots.Length;s++){
   var slot=slots[s];var region=CBEndfield.Classify(slot);
   var finish=EF25Studio.Suggest(slot);
   bool fibre=region==R.Hair||region==R.Fur||finish==EF25Studio.Finish.Fur;
   bool skip=slot.efSkip||exclude.Contains(s)||finish==EF25Studio.Finish.Transparent||
             region==R.Iris||region==R.Detail||region==R.Glint;
   int[] indices=mesh.GetTriangles(s);
   foreach(int i in indices){
    if(fibre&&!skip)hair[i]=true;else other[i]=true;
    if(region==R.Face&&!skip)face[i]=true;
   }
   if(skip)continue;
   if(fibre){
    for(int j=0;j<indices.Length;j+=3){Join(indices[j],indices[j+1]);Join(indices[j],indices[j+2]);
     Edge(indices[j],indices[j+1]);Edge(indices[j+1],indices[j+2]);Edge(indices[j+2],indices[j]);}
   }
   if(region==R.Hair&&slot.efBangs)triangles.AddRange(indices);else rest.AddRange(indices);
  }
  int fringe=triangles.Count/3;
  triangles.AddRange(rest);
  var fields=new Fields{contact=new float[count],tip=new float[count],endDistance=new float[count],hair=hair};
  var low=Enumerable.Repeat(float.MaxValue,count).ToArray();
  var high=Enumerable.Repeat(float.MinValue,count).ToArray();
  for(int i=0;i<count;i++)if(hair[i]){
   int root=Root(i);
   low[root]=Mathf.Min(low[root],pos[i].y);high[root]=Mathf.Max(high[root],pos[i].y);
  }
  // A short fringe may share its crown with a long lock. Propagate the
  // lowest reachable point along descending edges, separately per branch.
  var endY=pos.Select(v=>v.y).ToArray();
  foreach(int i in Enumerable.Range(0,count).Where(i=>hair[i]).OrderBy(i=>pos[i].y))
   foreach(int j in adjacent[i])if(pos[j].y<pos[i].y-.00001f)endY[i]=Mathf.Min(endY[i],endY[j]);
  for(int i=0;i<count;i++)if(hair[i]){
   if(other[i]){hair[i]=false;continue;}
   int root=Root(i);
   float length=high[root]-low[root];
   float drop=high[root]-pos[i].y;
   float span=Mathf.Clamp(length*.28f,.012f,.046f);
   float terminal=1-Mathf.SmoothStep(0,1,(pos[i].y-endY[i])/span);
   float rootGate=Mathf.SmoothStep(0,1,drop/Mathf.Max(.018f,length*.34f));
   fields.endDistance[i]=Mathf.Max(0,pos[i].y-endY[i]);
   fields.tip[i]=Mathf.Max(.68f*Mathf.Clamp01(drop/Mathf.Max(.024f,length)),terminal*rootGate);
  }
  if(profile.style.ef41)EF41Bake.Apply(mesh,profile,exclude,fields.hair);
  var proxy=new Mesh{indexFormat=mesh.indexFormat,name="EF27 Occlusion"};
  try{
   proxy.vertices=pos;proxy.triangles=triangles.ToArray();
   if(triangles.Count==0){
    fields.surface=new SurfaceBake.Data{bent=Enumerable.Repeat(Vector4.one,count).ToArray(),normal=new Vector4[count],thickness=new float[count]};
    return fields;
   }
   proxy.normals=mesh.normals;
   fields.surface=SurfaceBake.Compute(proxy,fields.contact,face,fringe);
  }finally{UnityEngine.Object.DestroyImmediate(proxy);}
  Debug.Log($"EF27 bake vertices={count} fringe={fringe} omitted={exclude.Count} near={fields.contact.Count(v=>v>.02f)} face={Enumerable.Range(0,count).Count(i=>face[i]&&fields.contact[i]>.02f)} tips={fields.tip.Count(v=>v>.72f)}");
  return fields;
 }
}
