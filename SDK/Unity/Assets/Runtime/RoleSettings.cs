using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CharacterBridge {
// Portable asset ABI. These are data only. Never instantiate an asset-defined
// type, load an assembly, or dispatch an arbitrary material pass.
[Serializable] public sealed class RoleSettings {
 [Serializable] public sealed class Outline {
  public string pass;
  public float width,maximum,referenceHeight,outerScale,outerOpacity,innerScale,innerOpacity;
 }
 [Serializable] public sealed class Contacts {public float chestRadius,thighRadius,headRadius;}
 [Serializable] public sealed class Gaze {
  public string head,left,right;
  public string[] channels;
  public float headResponse,eyeResponse;
  public bool continuous;
  [NonSerialized] public Vector2 intervalSeconds;
  [NonSerialized] public Vector4 excursion;
 }
 [Serializable] public sealed class Hem {
  public float[] sectors;
  public int panelSize;
  public float clearance,margin,lift,follow,sideFollow,spread;
 }
 [Serializable] public sealed class Idle {public string earToken,tailToken;}
 public Idle idle;
 [Serializable] public sealed class SoftSlider {
  public string id,name,prefix;
  public float value,max;
  [NonSerialized] public float gain;
  [NonSerialized] public SpringControls spring;
 }
 // Client-side overrides stay out of the portable role descriptor.
 public sealed class SpringControls {
  public const float MaxGain=32;
  public string section,label;
  public float response,frequency,damping,threshold,acceleration,travelMM;
 }
 public SoftSlider[] soft;
 [NonSerialized] public PmxPerformance performance;
 public RoleControl[] controls;
 public Hem hem;
 public int version;
 public string label;
 public Outline outline;
 public Contacts contacts;
 public Gaze gaze;
 public static string PathFor(string id)=>"Assets/Recipes/"+id+"/RoleSettings.json";
 public static RoleSettings Parse(string json){
  if(string.IsNullOrEmpty(json)||json.Length>16384)throw new InvalidDataException("Role settings size");
#if CB_IL2CPP
  var r=RigMetadata.ReadSettings<RoleSettings>(json);
#elif CB_CLIENT
  // JsonUtility can skip nested types in assemblies loaded after Unity startup.
  // Use a private serializer with no game converters or polymorphic metadata.
  var reader=Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings{
   TypeNameHandling=Newtonsoft.Json.TypeNameHandling.None,
   MetadataPropertyHandling=Newtonsoft.Json.MetadataPropertyHandling.Ignore,MaxDepth=12,CheckAdditionalContent=true
  });
  using var text=new StringReader(json);
  var r=reader.Deserialize(text,typeof(RoleSettings)) as RoleSettings;
#else
  var r=JsonUtility.FromJson<RoleSettings>(json);
#endif
  bool Range(float x,float lo,float hi)=>x>=lo&&x<=hi;
  bool Word(string v)=>!string.IsNullOrWhiteSpace(v)&&v.Length<=48&&v.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-');
  if(r==null||r.version!=1||!Word(r.label))throw new InvalidDataException("Role settings version or label");
  var o=r.outline;
  if(o!=null&&!string.IsNullOrEmpty(o.pass)){
   if(!Word(o.pass)||!Range(o.maximum,.1f,12)||!Range(o.width,0,o.maximum)||!Range(o.referenceHeight,480,4320)||
     !Range(o.outerScale,0,3)||!Range(o.innerScale,0,3)||!Range(o.outerOpacity,0,1)||!Range(o.innerOpacity,0,1))
    throw new InvalidDataException("Role outline");
  }else r.outline=null;
  var c=r.contacts;
  if(c!=null&&c.chestRadius==0&&c.thighRadius==0&&json.IndexOf("\"contacts\"",StringComparison.Ordinal)<0)c=r.contacts=null;
  if(c!=null&&(!Range(c.chestRadius,0,.4f)||!Range(c.thighRadius,0,.3f)||!Range(c.headRadius,0,.25f)))throw new InvalidDataException("Role contacts");
  // JsonUtility can materialize a missing nested class with empty fields.
  // An empty sector table means a legacy role without panel limits.
  if((r.hem?.sectors?.Length??0)==0)r.hem=null;
  var h=r.hem;
  if(h!=null&&(h.sectors==null||h.sectors.Length<3||h.sectors.Length>32||!h.sectors.All(v=>Range(v,-180,180))||
     !Range(h.clearance,0,.035f)||!Range(h.margin,0,.065f)||!Range(h.lift,0,.065f)||
     !Range(h.follow,0,1.3f)||!Range(h.sideFollow,0,1)||!Range(h.spread,0,1.8f)))
   throw new InvalidDataException("Role skirt support");
  if(h!=null && h.panelSize!=0 && (h.panelSize<2 || h.sectors.Length%h.panelSize!=0))throw new InvalidDataException("Panel width");
  if(r.idle!=null && string.IsNullOrEmpty(r.idle.earToken)&&string.IsNullOrEmpty(r.idle.tailToken))r.idle=null;
  if(r.idle!=null && (!Word(r.idle.earToken)||!Word(r.idle.tailToken)||r.idle.earToken==r.idle.tailToken))throw new InvalidDataException("Idle tokens");
  var g=r.gaze;
  if(g!=null&&string.IsNullOrEmpty(g.head)&&json.IndexOf("\"gaze\"",StringComparison.Ordinal)<0)g=r.gaze=null;
  if(g!=null&&(!Word(g.head)||!Word(g.left)||!Word(g.right)||g.left==g.right||g.channels==null||
   g.channels.Length!=4||!g.channels.All(Word)||g.channels.Distinct().Count()!=4||!Range(g.headResponse,.1f,80)||!Range(g.eyeResponse,.1f,80)))
   throw new InvalidDataException("Role gaze");
  RoleControl.Validate(r);
  var sliders=r.soft??Array.Empty<SoftSlider>();
  if(sliders.Length>16)throw new InvalidDataException("Too many physics controls");
  foreach(var slider in sliders){
   if(slider==null||!Word(slider.id)||!Word(slider.name)||!Word(slider.prefix)||
      !Range(slider.max,1,8)||!Range(slider.value,0,slider.max)||
      r.controls.Any(k=>string.Equals(k.id,slider.id,StringComparison.OrdinalIgnoreCase))||
      sliders.Any(k=>k!=slider&&k!=null&&(string.Equals(k.id,slider.id,StringComparison.OrdinalIgnoreCase)||
       k.name==slider.name||k.prefix?.StartsWith(slider.prefix,StringComparison.Ordinal)==true)))
    throw new InvalidDataException("Invalid physics control");
   slider.gain=slider.value;
  }
  return r;
 }
 public void ValidateSkin(SkinnedMeshRenderer skin){
  if(!skin||!skin.sharedMesh)throw new InvalidDataException("Missing role skin");
  if(outline!=null&&!skin.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord5))
   throw new InvalidDataException("Outline mesh channel missing");
  if(gaze!=null){
   var names=skin.bones.Select(t=>t.name).ToArray();
   if(!new[]{gaze.head,gaze.left,gaze.right}.All(names.Contains)||gaze.channels.Any(k=>skin.sharedMesh.GetBlendShapeIndex(k)<0))
    throw new InvalidDataException("Gaze bindings missing");
  }
 }
}
}
