using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
// Declarative inputs only. No callbacks, global properties or code supplied by a pack.
[Serializable] public sealed class RoleControl {
 public string id,name,group,description,target,property,channel,legacySection;
 public const int MaxControls=64;
 public const float MaxEyeMotion=5f;
 public float min,max,value;
 public int slot;
 // An optional bounded list for one artist control shared by several submeshes.
 public int[] also;
 public bool Matches(int index)=>index==slot || (also!=null && Array.IndexOf(also,index)>=0);
 IEnumerable<int> Slots(){
  yield return slot;
  if(also!=null)foreach(int index in also)yield return index;
 }
 public bool percent;
 [NonSerialized] int? propertyId;
 [NonSerialized] int component;
 int PropertyId=>propertyId??=Shader.PropertyToID(property);

 public static void Validate(RoleSettings role){
  if(role.controls==null)role.controls=Array.Empty<RoleControl>();
  if(role.controls.Length>MaxControls)throw new InvalidDataException("Too many role controls");
  var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  bool Word(string s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=48&&s.All(x=>char.IsLetterOrDigit(x)||x=='_'||x=='-');
  foreach(var c in role.controls){
   if(c==null||!Word(c.id)||!Word(c.name)||!Word(c.group)||!keys.Add("id/"+c.id)||!keys.Add("name/"+c.group+"/"+c.name)
    ||!(c.min>=-10000&&c.max<=10000&&c.min<c.max&&c.value>=c.min&&c.value<=c.max)
    ||(c.description?.Length??0)>240||(!string.IsNullOrEmpty(c.description)&&c.description.Any(char.IsControl)))
    throw new InvalidDataException("Invalid role control "+c?.id);
   if(c.also!=null&&(c.also.Length>31||c.also.Any(x=>x<0||x>255)||
      (c.also.Length!=0&&c.target!="vector"&&c.target!="float")))throw new InvalidDataException("Invalid shared slots "+c.id);
   if(!string.IsNullOrEmpty(c.legacySection)){
    if((c.legacySection!="渲染"&&c.legacySection!="动作视线")||c.name=="描边宽度"||!keys.Add("old/"+c.legacySection+"/"+c.name))
     throw new InvalidDataException("Invalid legacy key "+c.id);
   }
   if(c.target=="ambientRotation"){
    if(c.min<0||c.max>5||!keys.Add(c.target))throw new InvalidDataException("Ambient rotation range");
    continue;
   }
   if(c.target=="eyeMotion"){
    if(role.gaze==null||c.min<0||c.max>MaxEyeMotion||!keys.Add("eyeMotion"))throw new InvalidDataException("Eye motion requires role gaze");
    continue;
   }
   if((c.target!="float"&&c.target!="vector")||!Word(c.property)||!c.property.StartsWith("_",StringComparison.Ordinal)||c.slot<0||c.slot>255)
    throw new InvalidDataException("Invalid material control "+c.id);
   c.component=-1;
   if(c.target=="vector"){
    if(c.channel?.Length!=1||(c.component="xyzw".IndexOf(c.channel[0]))<0)throw new InvalidDataException("Expected xyzw "+c.id);
   }else if(!string.IsNullOrEmpty(c.channel))throw new InvalidDataException("Unexpected channel "+c.id);
   foreach(int index in c.Slots())if(!keys.Add("slot/"+index+"/"+c.property+"/"+c.component))throw new InvalidDataException("Duplicate material channel "+c.id);
   // Parsing and validation must also work before a Unity domain is available.
   c.propertyId=null;
  }
 }
 public static void ValidateShaders(RoleSettings role,Material[] materials,Shader portrait){
  if(role?.controls==null)return;
  foreach(var c in role.controls){
   if(c.target=="eyeMotion"||c.target=="ambientRotation")continue;
   _=c.PropertyId;
   foreach(int index in c.Slots()){
   if(index>=materials.Length||!materials[index])throw new InvalidDataException("Unknown material slot "+c.id);
   foreach(var shader in new[]{materials[index].shader,portrait}){
    int k=shader.FindPropertyIndex(c.property);
    if(k<0)throw new InvalidDataException("Missing "+c.property+" on "+shader.name);
    var type=shader.GetPropertyType(k);
    if(c.component<0?(type!=ShaderPropertyType.Float&&type!=ShaderPropertyType.Range):type!=ShaderPropertyType.Vector)
     throw new InvalidDataException("Property type mismatch "+c.id);
   }
   }
  }
 }
 public float Clamp(float input)=>float.IsNaN(input)||float.IsInfinity(input)?value:Mathf.Clamp(input,min,max);
 public void Apply(Material mat,float input){
  if(!mat||target=="eyeMotion"||target=="ambientRotation")return;
  input=Clamp(input);
  int key=PropertyId;
  if(component<0)mat.SetFloat(key,input);
  else{var v=mat.GetVector(key);v[component]=input;mat.SetVector(key,v);}
 }
}
}
