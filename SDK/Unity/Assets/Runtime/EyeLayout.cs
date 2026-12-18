using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace com.volcano.characterbridge {
// Serialized enum values are part of the portable profile. Append only.
public enum EyePart { None,White,Iris,Light,Shadow,Lash,BrowShade }
public sealed class EyeLayout {
 public readonly EyePart[] slots;
 public readonly LidMap lids;
 public readonly int shadow;
 public readonly float opacity;
 public readonly string origin;
 public bool Has(EyePart p)=>Array.IndexOf(slots,p)>=0;
 static readonly Dictionary<string,string> legacy=new Dictionary<string,string>();
 public static void LoadIndex(string records){
  legacy.Clear();
  if(string.IsNullOrEmpty(records)||records.Length>131072)return;
  foreach(string row in records.Split('\n')){
   var fields=row.Trim().Split(' ');
   if(fields.Length==2&&fields[0].Length==16&&fields[1].Length<=512&&fields[1].All(x=>x>='0'&&x<='6'))legacy[fields[0]]=fields[1];
  }
 }
 // No profile ID, slot numbering policy or geometry heuristic. Only use a
 // legacy authoring record if the entire submesh and texture layout matches.
 public static string Signature(Mesh mesh,Material[] mats){
  unchecked{
   ulong h=14695981039346656037UL;
   void Add(int value){h=(h^(uint)value)*1099511628211UL;}
   Add(mesh.vertexCount);Add(mesh.subMeshCount);Add(mesh.blendShapeCount);
   for(int i=0;i<mats.Length;i++){
    Add((int)mesh.GetIndexCount(i));
    var sub=mesh.GetSubMesh(i);Add(sub.firstVertex);Add(sub.vertexCount);
    var t=mats[i].mainTexture;Add(t?t.width:0);Add(t?t.height:0);
    var v=sub.bounds.center;Add(Mathf.RoundToInt(v.x*10000));Add(Mathf.RoundToInt(v.y*10000));Add(Mathf.RoundToInt(v.z*10000));
   }
   return h.ToString("X16");
  }
 }
 static EyePart Named(string name){
  string s=Regex.Replace(name??"","^M[0-9]+_","",RegexOptions.IgnoreCase).ToLowerInvariant().Replace(" (instance)","");
  s=Regex.Replace(s,@"[ _\-]","");if(s.StartsWith("mi"))s=s.Substring(2);
  if(Regex.IsMatch(s,@"^(目影|眼影|眼睑影|eyeshadow|lidshadow|upperlidshadow)[0-9]*$"))return EyePart.Shadow;
  if(Regex.IsMatch(s,@"^(眉睫影|眉影|睫影|lashshadow|browshadow)[0-9]*$"))return EyePart.BrowShade;
  if(Regex.IsMatch(s,@"^(目白|白目|眼白|faceeyewhite|sclera|eyewhite|eye[0-9]*bai)[0-9]*$"))return EyePart.White;
  if(Regex.IsMatch(s,@"^(目光|瞳高光|目hl|眼高光|glint|eyehighlight|catchlight|eyehi|eyehl)[0-9]*$"))return EyePart.Light;
  if(Regex.IsMatch(s,@"^(瞳|目|虹膜|iris|eye|eyeball)[0-9]*$"))return EyePart.Iris;
  if(Regex.IsMatch(s,@"^(睫|睫眉|睫毛|眼线|睫毛线|eyeliner|lashes|eyelash|faceeyelash)[0-9]*$"))return EyePart.Lash;
  return EyePart.None;
 }
 public static string Encode(string[] names)=>string.Concat(names.Select(n=>(char)('0'+(int)Named(n))));
 static EyePart Detect(Material m){
  int Read(string property)=>m.HasProperty(property)?Mathf.RoundToInt(m.GetFloat(property)):0;
  int eye=Read("_CBZenEye");
  if(eye>=1&&eye<=3)return (EyePart)eye;
  int feature=Read("_CBFeatureRole");
  if(feature>=3&&feature<=5)return (EyePart)(feature-2);
  return Named(m.name);
 }
 public EyeLayout(Profile p,SkinnedMeshRenderer skin){
  var mats=skin.sharedMaterials;slots=new EyePart[mats.Length];
  shadow=-1;origin="shader";
  if(!skin.sharedMesh||skin.sharedMesh.subMeshCount!=mats.Length||mats.Length>512||mats.Any(m=>!m))return;
  var map=p.eyeParts;
  if(!string.IsNullOrEmpty(map)&&map.Length==slots.Length&&map.All(x=>x>='0'&&x<='6'))origin="profile";
  else if(legacy.TryGetValue(Signature(skin.sharedMesh,mats),out map)&&map.Length==slots.Length)origin="catalog";
  else map=null;
  int count=0;
  for(int i=0;i<mats.Length;i++){
   var m=mats[i];
   EyePart kind=map!=null&&map[i]!='0'?(EyePart)(map[i]-'0'):Detect(m);
   if(kind==EyePart.Shadow){
    var v=m.HasProperty("_CBMmd")?m.GetVector("_CBMmd"):Vector4.zero;
    if(v.x!=3||!(v.y>=0&&v.y<=1))continue;
    count++;shadow=i;opacity=v.y;
   }
   slots[i]=kind;
  }
  if(count<=1)try{lids=new LidMap(p,skin,slots);}catch(Exception error){Debug.LogWarning("Eye calibration disabled: "+error.Message);}
  // Ambiguous layers stay under author control.
  if(count!=1){shadow=-1;for(int i=0;i<slots.Length;i++)if(slots[i]==EyePart.Shadow)slots[i]=EyePart.None;}
 }
 public bool OwnsOpacity(Profile p){
  if(shadow<0)return false;
  var controls=p.art?.role?.controls;
  return controls==null||!controls.Any(c=>c.id=="eyeShadowOpacity"||c.Matches(shadow)&&c.property=="_CBMmd"&&c.channel=="y");
 }
}
}
