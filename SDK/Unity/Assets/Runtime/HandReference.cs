using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace com.volcano.characterbridge {
// Maps directions between the SDK export template and the display skin.
// Only bind matrices are used. The current EFT pose can be anything at load.
internal static partial class HandReference {
 readonly struct Rest {
  public readonly string parent;
  public readonly Vector3 p;
  public readonly Quaternion q;
  public Rest(string par,Vector3 position,Quaternion rotation){parent=par;p=position;q=rotation;}
 }
 internal struct Joint {
  public Quaternion before,after;
  public Vector3 axis,incoming,outgoing;
  public float low,high;
  public bool Active=>Quaternion.Dot(after,after)>.5f;
  public Quaternion Apply(Quaternion q){
   if(high>0){
    var v=q*outgoing;
    float a=Mathf.Atan2(Vector3.Dot(axis,Vector3.Cross(incoming,v)),Vector3.Dot(incoming,v))*Mathf.Rad2Deg;
    if(a<low||a>high)q=Quaternion.AngleAxis(Mathf.Clamp(a,low,high)-a,axis)*q;
   }
   return before*q*after;
  }
 }
 static readonly string[] digits={"index","middle","ring","pinky","thumb"};
 static readonly ConditionalWeakTable<Mesh,Dictionary<string,Joint>> cache=new ConditionalWeakTable<Mesh,Dictionary<string,Joint>>();
 internal static Joint[] Bind(SkinnedMeshRenderer skin,ClipData clip){
  if(clip.emoteId<=0||clip.bone.Length<16||!skin||!skin.sharedMesh)return null;
  // Apply only a complete keyed hand. An isolated finger or wrist track
  // has no reliable parent frame, so leave it in the artist's local space.
  var keys=new HashSet<string>(clip.bone);
  bool Full(string side){
   if(!keys.Contains("hand_"+side))return false;
   foreach(string d in digits)for(int j=1;j<=3;j++)if(!keys.Contains(d+"_0"+j+"_"+side))return false;
   return true;
  }
  bool left=Full("l"),right=Full("r");
  if(!left&&!right)return null;
  var table=cache.GetValue(skin.sharedMesh,m=>Measure(skin));
  if(table.Count==0)return null;
  Joint[] result=null;
  for(int i=0;i<clip.bone.Length;i++){
   string name=clip.bone[i];
   if(!table.TryGetValue(name,out var value)||!(name.EndsWith("_l",StringComparison.Ordinal)?left:right))continue;
   if(result==null)result=new Joint[clip.bone.Length];
   result[i]=value;
  }
  return result;
 }
 static Dictionary<string,Joint> Measure(SkinnedMeshRenderer skin){
  var output=new Dictionary<string,Joint>();
  var mesh=skin.sharedMesh;var bind=mesh.bindposes;var bones=skin.bones;
  if(bind.Length!=bones.Length)return output;
  var target=new Dictionary<string,Rest>();
  var indices=new Dictionary<string,int>();
  for(int i=0;i<bones.Length;i++){
   var t=bones[i];if(!t||!source.ContainsKey(t.name))continue;
   var b=bind[i].inverse;
   target[t.name]=new Rest(t.parent?t.parent.name:null,b.GetColumn(3),b.rotation);
   indices[t.name]=i;
  }
  // Average the far cap of the tip because PMX end offsets often point vertically.
  // Restrict the search to rigid vertices so the palm cannot bias the estimate.
  Dictionary<int,List<Vector3>> caps=null;
  Vector3 Tip(string name,Vector3 fallback){
   if(!mesh.isReadable)return fallback;
   if(caps==null){
    caps=new Dictionary<int,List<Vector3>>();
    foreach(var pair in indices)if(pair.Key.Contains("_03_"))caps[pair.Value]=new List<Vector3>();
    var weights=mesh.boneWeights;var v=mesh.vertices;
    for(int j=0;j<weights.Length;j++){
     var w=weights[j];
     if(w.weight0>.999f&&caps.TryGetValue(w.boneIndex0,out var list))
      list.Add(v[j]-target[bones[w.boneIndex0].name].p);
    }
   }
   var pts=caps[indices[name]];
   if(pts.Count<6)return fallback;
   pts.Sort((x,y)=>y.sqrMagnitude.CompareTo(x.sqrMagnitude));
   var tip=Vector3.zero;for(int i=0;i<6;i++)tip+=pts[i];
   return Vector3.Dot(tip.normalized,fallback.normalized)>.55f?tip.normalized:fallback;
  }
  foreach(string side in new[]{"l","r"}){
   string h="hand_"+side;
   if(!target.TryGetValue(h,out var wrist)||wrist.parent!=source[h].parent)continue;
   bool valid=true,aligned=true;
   foreach(string d in digits){
    string a=d+"_01_"+side,b=d+"_02_"+side,c=d+"_03_"+side;
    if(!target.ContainsKey(a)||!target.ContainsKey(b)||!target.ContainsKey(c)||
       target[b].parent!=a||target[c].parent!=b||
       (target[a].parent!=h&&target[a].parent!=source[a].parent)){valid=false;break;}
    if(!target.ContainsKey(target[a].parent)){valid=false;break;}
    if(target[a].parent!=source[a].parent)aligned=false;
    foreach(var pair in new[]{(a,b),(b,c)}){
     var x=target[pair.Item1];var y=target[pair.Item2];
     if((y.p-x.p).sqrMagnitude<1e-8f){valid=false;break;}
     var u=source[pair.Item1];var v=source[pair.Item2];
     if(Vector3.Angle(Quaternion.Inverse(x.q)*(y.p-x.p),Quaternion.Inverse(u.q)*(v.p-u.p))>2)aligned=false;
    }
   }
   if(!valid||aligned)continue;
   Quaternion Frame(Dictionary<string,Rest> t){
    var f=t["middle_01_"+side].p-t[h].p;
    var r=t["index_01_"+side].p-t["pinky_01_"+side].p;
    return Vector3.Cross(f,r).sqrMagnitude<1e-10f?default:Quaternion.LookRotation(f,r);
   }
   var frame=Frame(target);if(Quaternion.Dot(frame,frame)<.9f)continue;
   var palm=Frame(source)*Quaternion.Inverse(frame);
   Quaternion Change(string k,Quaternion world)=>Quaternion.Inverse(source[k].q)*world*target[k].q;
   var hand=Change(h,palm);
   output[h]=new Joint{before=Quaternion.identity,after=hand};
   foreach(string d in digits){
    var a=d+"_01_"+side;var b=d+"_02_"+side;var c=d+"_03_"+side;
    var srcA=source[b].p-source[a].p;var srcB=source[c].p-source[b].p;
    var srcC=source[c].q*(side=="l"?Vector3.left:Vector3.right);
    var dstA=target[b].p-target[a].p;var dstB=target[c].p-target[b].p;
    var dstC=Tip(c,dstB);
    Quaternion Fit(string k,Vector3 from,Vector3 to)=>Change(k,Quaternion.FromToRotation(palm*from,to)*palm);
    var ca=Fit(a,dstA,srcA);var cb=Fit(b,dstB,srcB);var cc=Fit(c,dstC,srcC);
    // Collapse the static metacarpal into the first keyed phalanx when absent.
    var parent=target[a].parent;
    var prefix=Quaternion.Inverse(target[parent].q)*wrist.q*Quaternion.Inverse(hand)*
               Quaternion.Inverse(source[h].q)*source[source[a].parent].q;
    output[a]=new Joint{before=prefix,after=ca};
    var normal=Vector3.Cross(srcA,srcB).normalized;
    Joint Hinge(string k,Quaternion pre,Quaternion post,Vector3 x,Vector3 y,float low,float high){
     var inv=Quaternion.Inverse(source[source[k].parent].q);
     return new Joint{before=Quaternion.Inverse(pre),after=post,axis=inv*normal,
       incoming=inv*x.normalized,outgoing=Quaternion.Inverse(source[k].q)*y.normalized,low=low,high=high};
    }
    output[b]=Hinge(b,ca,cb,srcA,srcB,d=="thumb"?-30:-7,112);
    output[c]=Hinge(c,cb,cc,srcB,srcC,d=="thumb"?-32:-12,90);
   }
  }
  return output;
 }
}
}
