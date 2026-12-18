using System;
using System.Linq;
using UnityEngine;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;
public static class SurfaceCheck {
 public const int N=32,H=13;
 public static float[] Cast(Rig rig,SkinnedMeshRenderer s,bool outer,bool trim=false){
  var mesh=new Mesh();s.BakeMesh(mesh);
  var v=mesh.vertices;var faces=mesh.triangles;
  var bones=rig.Skin.bones;
  var p=bones.First(t=>t.name=="pelvis").position;var chest=(bones.First(t=>t.name=="upperarm_l").position+bones.First(t=>t.name=="upperarm_r").position)*.5f;
  var weights=trim?s.sharedMesh.boneWeights:null;
  var valid=Array.ConvertAll(bones,t=>t.name.Contains("spine")||t.name=="pelvis"||t.name.Contains("clavicle"));
  float[] hit=new float[H*N];
  for(int i=0;i<v.Length;i++)v[i]+=s.transform.position;
  for(int row=0;row<H;row++){
   var origin=Vector3.Lerp(p,chest,.18f+row*.063f);
   for(int k=0;k<faces.Length;k+=3){
    int a=faces[k],b=faces[k+1],c=faces[k+2];
    if(trim&&!valid[weights[a].boneIndex0]&&!valid[weights[b].boneIndex0]&&!valid[weights[c].boneIndex0])continue;
    var x=v[a]-origin;var y=v[b]-origin;var z=v[c]-origin;
    if((x.y>0)==(y.y>0)&&(x.y>0)==(z.y>0))continue;
    if((x.y>0)==(y.y>0)){var tmp=x;x=z;z=tmp;}
    else if((x.y>0)==(z.y>0)){var tmp=x;x=y;y=tmp;}
    var u=x+(y-x)*(x.y/(x.y-y.y));var w=x+(z-x)*(x.y/(x.y-z.y));
    for(int j=0;j<N;j++){
     float angle=j*(Mathf.PI*2/N),sn=Mathf.Sin(angle),cs=Mathf.Cos(angle);
     float f=u.x*cs-u.z*sn,g=w.x*cs-w.z*sn;
     if(f*g>0||Mathf.Abs(f-g)<1e-7f)continue;
     var q=u+(w-u)*(f/(f-g));float r=q.x*sn+q.z*cs;
     if(r<.045f||r>.38f)continue;
     int i=N*row+j;
     if(hit[i]==0||(outer?r>hit[i]:r<hit[i]))hit[i]=r;
    }
   }
  }
  Object.DestroyImmediate(mesh);return hit;
 }
 public static void Report(string key,float[] body,float[] gear){
  string line="MEASURE "+key;
  for(int d=0;d<4;d++){
   var a=Enumerable.Range(0,N*H).Where(i=>body[i]>0&&gear[i]>0&&((i%N+4)%N)/8==d).Select(i=>(gear[i]-body[i])*1000).OrderBy(v=>v).ToArray();
   if(a.Length==0)continue;
   line+=$" {d}:{a.Length} {a[a.Length/4]:F0}/{a[a.Length/2]:F0}/{a[a.Length*3/4]:F0}";
  }
  Debug.Log(line);
  var gaps=Enumerable.Range(0,N*H).Where(i=>body[i]>0&&gear[i]>0).Select(i=>(gear[i]-body[i])*1000).ToArray();
  if(gaps.Length>0)Debug.Log($"METRIC {key} {gaps.Length} {gaps.Count(v=>v< -3)} {gaps.Count(v=>v>30)} {gaps.Average(v=>Mathf.Max(0,-v-3)):F2} {gaps.Average(v=>Mathf.Max(0,v-30)):F2}");
 }
}
