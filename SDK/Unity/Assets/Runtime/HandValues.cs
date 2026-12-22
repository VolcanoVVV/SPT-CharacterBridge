using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CharacterBridge {
public sealed class HandValues {
 public sealed class Field {
  public readonly string key,label,group;
  public readonly float initial,lo,hi;
  public Field(string key,string label,float initial,float lo,float hi,string group="手部接触"){
   this.key=key;this.label=label;this.initial=initial;this.lo=lo;this.hi=hi;this.group=group;
  }
  public float Clamp(float x)=>float.IsNaN(x)||float.IsInfinity(x)?initial:Math.Max(lo,Math.Min(hi,x));
 }
 public static readonly Field[] Schema={
  new Field("palm","掌心贴合",1,0,1),
  new Field("depth","掌面偏移（毫米）",0,-12,12),
  new Field("thumb","拇指修正",.86f,0,1),
  new Field("fingers","四指修正",.76f,0,1),
  new Field("blend","接触过渡（毫秒）",95,30,300),
  new Field("fp","第一人称修正",1,0,1),
  new Field("cuff","袖口避让",1,0,1.5f),
  new Field("debug","显示接触误差（0 关 / 1 开）",0,0,1)
 };
 readonly Dictionary<string,float> values=new Dictionary<string,float>();
 public int Revision {get;private set;}
 public HandValues(){foreach(var f in Schema)values.Add(f.key,f.initial);}
 public float this[string key]=>values[key];
 public void Set(Field f,float value){
  float x=f.Clamp(value);
  if(values[f.key]==x)return;
  values[f.key]=x;
  Revision++;
 }
 [Serializable] public class Entry {public string key;public float value;}
 [Serializable] public class Document {public int version;public string role;public Entry[] changes;}
#if CB_IL2CPP
 static readonly System.Text.Json.JsonSerializerOptions Json=new(){
  IncludeFields=true,WriteIndented=true,MaxDepth=6,AllowDuplicateProperties=false
 };
#endif
 public string Encode(string role){
  var list=new List<Entry>();
  foreach(var f in Schema)if(this[f.key]!=f.initial)list.Add(new Entry{key=f.key,value=this[f.key]});
  var doc=new Document{version=2,role=role,changes=list.ToArray()};
#if CB_IL2CPP
  return System.Text.Json.JsonSerializer.Serialize(doc,Json);
#elif CB_CLIENT
  // Unity may omit arrays of nested types in dynamically loaded assemblies.
  var writer=new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
  new Newtonsoft.Json.JsonSerializer{Formatting=Newtonsoft.Json.Formatting.Indented}.Serialize(writer,doc);
  return writer.ToString();
#else
  return JsonUtility.ToJson(doc,true);
#endif
 }
 public void Decode(string text,string role){
  if(string.IsNullOrWhiteSpace(text)||text.Length>32768)throw new InvalidDataException("HandOverrides length");
#if CB_IL2CPP
  var doc=System.Text.Json.JsonSerializer.Deserialize<Document>(text,Json);
#elif CB_CLIENT
  using var reader=new Newtonsoft.Json.JsonTextReader(new StringReader(text)){MaxDepth=6};
  var doc=new Newtonsoft.Json.JsonSerializer{CheckAdditionalContent=true}.Deserialize<Document>(reader);
#else
  var doc=JsonUtility.FromJson<Document>(text);
#endif
  if(doc==null||doc.version!=2||doc.role!=role||doc.changes==null||doc.changes.Length>Schema.Length)
   throw new InvalidDataException("HandOverrides version/role");
  var pending=new Dictionary<string,float>();
  foreach(var v in doc.changes){
   if(v==null||v.key==null||pending.ContainsKey(v.key)||!Array.Exists(Schema,f=>f.key==v.key))throw new InvalidDataException("HandOverrides key");
   pending.Add(v.key,v.value);
  }
  foreach(var f in Schema)Set(f,pending.TryGetValue(f.key,out float v)?v:f.initial);
 }
}
}
