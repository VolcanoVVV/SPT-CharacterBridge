using System;
using System.Collections.Generic;
using UnityEngine;

namespace com.volcano.characterbridge {
// Exact SDK channels take priority. On simpler MMD meshes fold symmetric
// channels into the available whole-face key without adding the two sides.
internal sealed class ExpressionMap {
 struct Input {public int curve;public float gain;}
 sealed class Output {
  public int index;
  public readonly List<Input> inputs=new List<Input>();
 }
 readonly List<Output> outputs=new List<Output>();
 public bool Blink {get;private set;}
 public bool Any=>outputs.Count>0;

 static int Find(Mesh mesh,string key,out float gain){
  gain=1;
  int exact=mesh.GetBlendShapeIndex(key);
  if(exact>=0)return exact;
  if(!key.EndsWith("_pose",StringComparison.Ordinal))return -1;
  var name=key.Substring(0,key.Length-5);
  if(name.StartsWith("R_",StringComparison.Ordinal)||name.StartsWith("L_",StringComparison.Ordinal))
   name=name.Substring(2);
  string alias;
  switch(name){
   case "smile":alias="grin";break; // MMD 'smile' often closes the eyes.
   case "wide":alias="surprise";gain=.85f;break;
   case "brow_up":case "brow_down":alias=name;gain=.5f;break;
   case "frown":alias="frown";break;
   case "phoneme_oo":alias="mouth_u";gain=.5f;break;
   case "phoneme_ch":alias="mouth_i";gain=.48f;break;
   case "lip_corner_wide":alias="mouth_i";gain=.28f;break;
   case "lip_corner_narrow":alias="mouth_u";gain=.28f;break;
   case "blink":alias="blink";break;
   default:return -1;
  }
  return mesh.GetBlendShapeIndex(alias);
 }
 public static bool Supports(Mesh mesh,string key)=>Find(mesh,key,out _)>=0;
 public ExpressionMap(Mesh mesh,ClipData d){
  var byIndex=new Dictionary<int,Output>();
  for(int i=0;i<d.shape.Length;i++){
   string key=d.shape[i];
   int index=Find(mesh,key,out float gain);
   if(index<0){
    if(d.emoteId==0)throw new Exception("Invalid expression binding "+key);
    continue;
   }
   // A zero-filled blink curve must not suppress the model's natural blinks.
   if(d.emoteId>0&&!Array.Exists(d.weights[i],w=>w>.001f))continue;
   if(!byIndex.TryGetValue(index,out var output)){
    output=new Output{index=index};byIndex.Add(index,output);outputs.Add(output);
   }
   output.inputs.Add(new Input{curve=i,gain=gain});
   if(key.EndsWith("_blink_pose",StringComparison.Ordinal)||key=="blink_pose")Blink=true;
  }
 }
 public void Clear(SkinnedMeshRenderer skin){
  foreach(var o in outputs)skin.SetBlendShapeWeight(o.index,0);
 }
 public void Sample(SkinnedMeshRenderer skin,float[][] weights,int i,float t,float mix){
  foreach(var o in outputs){
   float value=float.NegativeInfinity;
   foreach(var input in o.inputs){
    var w=weights[input.curve];
    value=Mathf.Max(value,Mathf.Lerp(w[i],w[i+1],t)*input.gain);
   }
   skin.SetBlendShapeWeight(o.index,value*mix);
  }
 }
}
}
