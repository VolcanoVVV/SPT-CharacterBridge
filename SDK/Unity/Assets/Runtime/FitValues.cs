using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CharacterBridge {
public sealed class FitValues {
 public sealed class Field {
  public readonly string key,label,group;
  public readonly float initial,lo,hi;
  public Field(string key,string label,float initial,float lo,float hi,string group="装备适配"){
   this.key=key;this.label=label;this.initial=initial;this.lo=lo;this.hi=hi;this.group=group;
  }
  public float Clamp(float x)=>float.IsNaN(x)||float.IsInfinity(x)?initial:Math.Max(lo,Math.Min(hi,x));
 }
 public static readonly Field[] Schema={
  new Field("arms","自然垂手修正",1,0,1),new Field("clearance","垂手外移（毫米）",0,-35,70),
  new Field("helmetWidth","头盔宽度",1,.85f,1.35f),new Field("helmetHeight","头盔高度",1,.85f,1.35f),
  new Field("helmetDepth","头盔深度",1,.85f,1.35f),new Field("helmetLift","头盔上移（毫米）",0,-70,90),
  new Field("helmetForward","头盔前移（毫米）",0,-70,70),
  new Field("glassesWidth","眼镜宽度",1,.75f,1.4f),new Field("glassesLift","眼镜上移（毫米）",0,-50,50),
  new Field("glassesForward","眼镜前移（毫米）",0,-60,65),new Field("tilt","眼镜俯仰（度）",0,-24,24),
  new Field("earWidth","耳机间距",1,.8f,1.45f),new Field("earLift","耳机上移（毫米）",0,-65,65),
  new Field("faceForward","面罩前移（毫米）",0,-50,60),
  new Field("armor","胸甲前方留量（毫米）",0,-20,65),new Field("vest","胸挂前方留量（毫米）",0,-20,65),
  new Field("stack","叠穿额外间距（毫米）",18,0,65),
  new Field("conform","胸挂局部贴合",1,0,1),
  new Field("compress","穿戴收束强度",.72f,0,1),
  new Field("damping","穿戴局部减振",.75f,0,1),
  new Field("mask","覆盖遮罩（0 关 / 1 开）",0,0,1)
 };
 readonly Dictionary<string,float> values=new Dictionary<string,float>();
 public int Revision {get;private set;}
 public float RebuildAt {get;private set;}
 public FitValues(){foreach(var f in Schema)values.Add(f.key,f.initial);}
 public float this[string key]=>values[key];
 public void Set(Field f,float value){
  float x=f.Clamp(value);
  if(values[f.key]==x)return;
  values[f.key]=x;
  if(f.key=="arms"||f.key=="clearance"||f.key=="damping"||f.key=="compress")return;
  Revision++;RebuildAt=Time.unscaledTime+.14f;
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
  if(string.IsNullOrWhiteSpace(text)||text.Length>32768)throw new InvalidDataException("EquipmentOverrides length");
#if CB_IL2CPP
  var doc=System.Text.Json.JsonSerializer.Deserialize<Document>(text,Json);
#elif CB_CLIENT
  using var reader=new Newtonsoft.Json.JsonTextReader(new StringReader(text)){MaxDepth=6};
  var doc=new Newtonsoft.Json.JsonSerializer{CheckAdditionalContent=true}.Deserialize<Document>(reader);
#else
  var doc=JsonUtility.FromJson<Document>(text);
#endif
  if(doc==null||doc.version!=2||doc.role!=role||doc.changes==null||doc.changes.Length>Schema.Length)
   throw new InvalidDataException("EquipmentOverrides version/role");
  var pending=new Dictionary<string,float>();
  foreach(var v in doc.changes){
   if(v==null||v.key==null||pending.ContainsKey(v.key)||!Array.Exists(Schema,f=>f.key==v.key))throw new InvalidDataException("EquipmentOverrides key");
   pending.Add(v.key,v.value);
  }
  foreach(var f in Schema)Set(f,pending.TryGetValue(f.key,out float v)?v:f.initial);
 }
}
}
