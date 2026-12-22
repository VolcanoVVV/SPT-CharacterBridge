using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace CharacterBridge {
// All distances in this profile are measured in metres in scaled bind space.
[Serializable] public sealed class EquipmentProfile {
 public const int Rows=11;
#if CB_IL2CPP
 [System.Text.Json.Serialization.JsonRequired]
#endif
 public int version=2,vertices;
 public string role,left,right;
#if CB_IL2CPP
 [System.Text.Json.Serialization.JsonRequired]
#endif
 public Vector3 pelvis,shoulder,eye;
 public float halfSpan,eyeGap;
#if CB_IL2CPP
 [System.Text.Json.Serialization.JsonRequired]
#endif
 public float[] front=new float[Rows],width=new float[Rows];
 static bool InRange(Vector3 v)=>v.x*v.x+v.y*v.y+v.z*v.z<36;
 public bool Eyes=>eyeGap>.025f&&eyeGap<.18f;
 public bool Valid(string id,int count)=>version==2&&role==id&&vertices==count&&
    halfSpan>.045f&&halfSpan<.45f&&shoulder.y-pelvis.y>.12f&&shoulder.y-pelvis.y<1.2f&&
    front!=null&&width!=null&&front.Length==Rows&&width.Length==Rows&&
    InRange(pelvis)&&InRange(shoulder)&&InRange(eye)&&
    Array.TrueForAll(front,x=>x>=0&&x<=.32f)&&Array.TrueForAll(width,x=>x>=0&&x<=.36f);
 static readonly ConditionalWeakTable<Mesh,EquipmentProfile> cache=new ConditionalWeakTable<Mesh,EquipmentProfile>();
 public static EquipmentProfile Get(Profile p,SkinnedMeshRenderer s){
  var mesh=s.sharedMesh;
  if(p.equipment!=null&&p.equipment.Valid(p.id,mesh.vertexCount))return p.equipment;
  if(cache.TryGetValue(mesh,out var old)&&old.role==p.id)return old;
  var result=Measure(p,s,p.art?.role?.performance?.eyes);
  cache.Remove(mesh);cache.Add(mesh,result);return result;
 }
 public static EquipmentProfile Measure(Profile p,SkinnedMeshRenderer s,string[] eyes){
  var mesh=s.sharedMesh;
  var result=new EquipmentProfile{role=p.id,vertices=mesh.vertexCount};
  var bones=s.bones;var bind=mesh.bindposes;
  var ids=new Dictionary<string,int>();
  for(int i=0;i<bones.Length&&i<bind.Length;i++)if(bones[i])ids[bones[i].name]=i;
  Vector3 Point(int i)=>(Vector3)bind[i].inverse.GetColumn(3)*p.scale;
  bool Pair(string a,string b){
   if(string.IsNullOrEmpty(a)||string.IsNullOrEmpty(b)||!ids.TryGetValue(a,out int l)||!ids.TryGetValue(b,out int r))return false;
   var x=Point(l);var y=Point(r);
   result.eyeGap=Vector3.Distance(x,y);
   if(!result.Eyes)return false;
   result.left=a;result.right=b;result.eye=(x+y)*.5f;return true;
  }
  var gaze=p.art?.role?.gaze;
  if(!(eyes?.Length>=2&&Pair(eyes[0],eyes[1]))&&!Pair(gaze?.left,gaze?.right)&&
     !Pair("L_eye","R_eye")&&!Pair("eye_l","eye_r")&&!Pair("LeftEye","RightEye"))Pair("Eye.L","Eye.R");
  if(!ids.TryGetValue(p.root,out int root)||!ids.TryGetValue("head",out int head))return result;
  result.pelvis=Point(root);
  var arms=Array.FindAll(p.chains,c=>c.end.StartsWith("hand_",StringComparison.Ordinal)||
    p.palms!=null&&Array.Exists(p.palms,t=>t.wrist==c.end));
  if(arms.Length!=2||!ids.TryGetValue(arms[0].start,out int a)||!ids.TryGetValue(arms[1].start,out int b))return result;
  var l=Point(a);var r=Point(b);
  result.shoulder=(l+r)*.5f;result.halfSpan=Mathf.Abs(l.x-r.x)*.5f;
  if(!result.Valid(p.id,mesh.vertexCount)||!mesh.isReadable||mesh.vertexCount>350000)return result;
  var ok=TorsoBones(p,bones);
  var v=mesh.vertices;var w=mesh.boneWeights;
  if(w.Length!=v.Length)return result;
  // Bounded histograms retain the upper contour without counting isolated buckles.
  var depth=new int[Rows,161];var span=new int[Rows,181];
  for(int i=0;i<v.Length;i++){
   if(!ok[w[i].boneIndex0])continue;
   var pos=v[i]*p.scale;
   float h=result.Height(pos);
   if(h<.12f||h>1.10f)continue;
   var local=pos-result.Center(h);
   float x=Mathf.Abs(local.x);
   if(local.z<0||local.z>.32f||x>result.halfSpan*1.35f)continue;
   int j=Mathf.Clamp(Mathf.RoundToInt((h-.15f)*11),0,Rows-1);
   span[j,Mathf.Min(180,Mathf.RoundToInt(x*500))]++;
   if(x<result.halfSpan*.88f)depth[j,Mathf.RoundToInt(local.z*500)]++;
  }
  float Quantile(int[,] data,int row){
   int count=0;
   for(int k=0;k<data.GetLength(1);k++)count+=data[row,k];
   if(count<5)return 0;
   int trim=Mathf.FloorToInt(count*.045f);
   for(int k=data.GetLength(1)-1;k>=0;k--)if((trim-=data[row,k])<0)return k*.002f;
   return 0;
  }
  for(int i=0;i<Rows;i++){result.front[i]=Quantile(depth,i);result.width[i]=Quantile(span,i);}
  return result;
 }
 public static bool[] TorsoBones(Profile p,Transform[] bones){
  var root=Array.Find(bones,b=>b&&b.name==p.root);
  var reject=new HashSet<string>{"head","neck_01"};
  foreach(var c in p.chains)reject.Add(c.start);
  var valid=new bool[bones.Length];
  if(root)for(int i=0;i<bones.Length;i++){
   for(var b=bones[i];b;b=b.parent){
    if(reject.Contains(b.name))break;
    if(b==root){valid[i]=true;break;}
   }
  }
  return valid;
 }
 public float Height(Vector3 v)=>(v.y-pelvis.y)/Mathf.Max(.12f,shoulder.y-pelvis.y);
 public Vector3 Center(float h)=>Vector3.LerpUnclamped(pelvis,shoulder,h);
 public float Sample(float[] values,float h){
  float f=Mathf.Clamp((h-.15f)*11,0,Rows-1);
  int i=Mathf.FloorToInt(f);
  return Mathf.Lerp(values[i],values[Math.Min(i+1,Rows-1)],f-i);
 }
 public static float Ramp(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
 public float Chest(Vector3 point){
  float h=Height(point);
  var d=point-Center(h);
  return Ramp(.36f,.64f,h)*Ramp(1.02f,.83f,h)*Ramp(.012f,.065f,d.z)*Ramp(1.09f,.66f,Mathf.Abs(d.x)/halfSpan);
 }
}
}
