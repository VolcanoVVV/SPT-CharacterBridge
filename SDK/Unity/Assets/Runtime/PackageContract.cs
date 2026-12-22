using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CharacterBridge {
 // The serialized contract is additive. Never infer a future major from missing fields.
 [Serializable] public sealed class PackageContract {
  public const string Address="assets/characterbridge.json";
  public string id,version,sdkVersion,minimumClient,vertexLayout;
  public int packageFormat,renderApi,rigApi,workshopApi;
  public string[] requiredFeatures,optionalFeatures;
  [NonSerialized] public string[] unavailable=Array.Empty<string>();
  static readonly string[] Known={"Portrait","EmbeddedRenderer","RestV2","Lighting3","PMX","RoleSettings"};
  static Version Number(string text,string field){
   if(text==null||text.Length>40||!Version.TryParse(text,out var n)||n.Build<0)
    throw new InvalidDataException("CB101 invalid "+field+" version");
   return new Version(n.Major,n.Minor,n.Build,Math.Max(0,n.Revision));
  }
  public static PackageContract Create(string id,string[] features){
   return new PackageContract{id=id,packageFormat=BridgeRelease.Contract,version="1.0.0",
    vertexLayout=features.Contains("RestV2")?"RestColor32F":"BindUV4",sdkVersion=BridgeRelease.Version,minimumClient=BridgeRelease.Version,renderApi=2,rigApi=1,workshopApi=1,
    requiredFeatures=features,optionalFeatures=Array.Empty<string>()};
  }
  internal static PackageContract ForProfile(string id,int renderApi,string json){
   // Only an absent descriptor selects the legacy envelope.
   var m=json==null?new PackageContract{id=id,packageFormat=0,renderApi=renderApi,rigApi=1,workshopApi=1,
    version="legacy",requiredFeatures=new[]{"Portrait"},optionalFeatures=Array.Empty<string>()}:Parse(json,id);
   if(renderApi!=m.renderApi)throw new InvalidDataException("CB111 renderer manifest mismatch");
   if(renderApi!=2)throw new InvalidDataException("CB112 unsupported render API "+renderApi);
   return m;
  }
#if CB_IL2CPP
  static readonly System.Text.Json.JsonSerializerOptions Options=new(){
   IncludeFields=true,AllowDuplicateProperties=false,MaxDepth=8
  };
#endif
  public static PackageContract Parse(string json,string role){
   if(string.IsNullOrEmpty(json)||json.Length>16384)throw new InvalidDataException("CB100 package descriptor size");
#if CB_IL2CPP
   var m=System.Text.Json.JsonSerializer.Deserialize<PackageContract>(json,Options);
#elif CB_CLIENT
   var reader=Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings{
    TypeNameHandling=Newtonsoft.Json.TypeNameHandling.None,
    MetadataPropertyHandling=Newtonsoft.Json.MetadataPropertyHandling.Ignore,MaxDepth=8,CheckAdditionalContent=true
   });
   using var text=new StringReader(json);
   var m=reader.Deserialize(text,typeof(PackageContract)) as PackageContract;
#else
   var m=JsonUtility.FromJson<PackageContract>(json);
#endif
   if(m==null||string.IsNullOrEmpty(role)||m.id!=role)throw new InvalidDataException("CB102 package ID mismatch");
   if(m.packageFormat!=BridgeRelease.Contract)throw new InvalidDataException("CB103 unsupported package format "+m.packageFormat+"; check client version");
   Number(m.version,"role");Number(m.sdkVersion,"SDK");
   if(Number(m.minimumClient,"client")>Number(BridgeRelease.Version,"client"))
    throw new InvalidDataException("CB104 requires CharacterBridge "+m.minimumClient+", current "+BridgeRelease.Version);
   if(m.rigApi!=1||m.workshopApi!=1||m.renderApi!=2)throw new InvalidDataException("CB105 unsupported rig/workshop/render API");
   var names=new HashSet<string>(StringComparer.Ordinal);
   m.requiredFeatures=m.requiredFeatures??Array.Empty<string>();
   m.optionalFeatures=m.optionalFeatures??Array.Empty<string>();
   foreach(var feature in m.requiredFeatures.Concat(m.optionalFeatures)){
    if(string.IsNullOrWhiteSpace(feature)||feature.Length>64||!feature.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='.')||!names.Add(feature)||names.Count>64)
     throw new InvalidDataException("CB106 invalid or duplicate feature");
   }
   foreach(var feature in m.requiredFeatures)
    if(!Known.Contains(feature))throw new InvalidDataException("CB107 missing required feature "+feature);
   if(m.vertexLayout!=(m.requiredFeatures.Contains("RestV2")?"RestColor32F":"BindUV4"))
    throw new InvalidDataException("CB114 inconsistent vertex layout");
   m.unavailable=m.optionalFeatures.Except(Known).ToArray();
   return m;
  }
  public void VerifyFeatures(IEnumerable<string> actual){
   var features=new HashSet<string>(actual);
   foreach(var name in requiredFeatures)if(!features.Contains(name))
    throw new InvalidDataException("CB108 declared feature missing from role "+name);
   if(features.Contains("RestV2")&&!requiredFeatures.Contains("RestV2"))
    throw new InvalidDataException("CB109 RestV2 requires an explicit dependency");
  }
 }
}
