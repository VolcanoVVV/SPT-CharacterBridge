using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
namespace CharacterBridge {
[Serializable] public sealed class Emote {
 public DanceProp[] props;
 public int id;
 public bool characterIdle;
 // Legacy face packs also used the idle icon. Only body idles are private.
 public bool IsIdle=>characterIdle||(data?.bone?.Length>0&&
  (clip.EndsWith("_Idle",StringComparison.OrdinalIgnoreCase)||string.Equals(clip,"LobbyIdle",StringComparison.OrdinalIgnoreCase)||
   string.Equals(clip,"Idle",StringComparison.OrdinalIgnoreCase)||icon=="idle"&&id==2));
 internal Emote Slot(int slot){
  if(id==slot)return this;
  var copy=(Emote)MemberwiseClone();copy.characterIdle=IsIdle;copy.id=slot;copy.data=data.Slot(slot);return copy;
 }
 public string name,clip,icon,audio,audioHash,sync,intro,introHash,fit;
 internal bool Retired=>clip=="SideBeat";
 [NonSerialized] public AudioClip sound,introSound;
 [NonSerialized] public uint signature;
 public void Bind(ClipData track,AudioClip trackAudio,AudioClip opening=null){
  data=track;track.emoteId=id;sound=trackAudio;
  introSound=opening;
  if(opening&&!sound)throw new InvalidDataException("Intro requires loop audio "+name);
  DancePlan plan=null;
  if(sound){
   plan=DancePlan.Create(track.duration,(double)sound.samples/sound.frequency,
     opening?(double)opening.samples/opening.frequency:0,fit,track.Seam);
   track.plan=plan;track.period=plan.period;
  }
  string key=(string.IsNullOrEmpty(sync)?clip:sync)+"|"+((int)Math.Round(track.duration*1000)).ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+(sound?audioHash:"");
  if(opening||(sound&&plan.mode!="aligned"))
   key+="|v2|"+introHash+"|"+plan.mode+"|"+((int)Math.Round(plan.lead*1000)).ToString(System.Globalization.CultureInfo.InvariantCulture);
  uint hash=2166136261;foreach(char c in key)hash=unchecked((hash^c)*16777619);
  signature=hash==0?1:hash;
  // Original action signature, independent of the current character or wheel slot.
  // Keep the original clip key, duration, face track and network identity.
  if(signature==0x8500deacu&&track.frames==97&&clip.EndsWith("_Smirk",StringComparison.Ordinal)){
   name="以下犯上";track.pairedHands=true;
  }
 }
 [NonSerialized] public ClipData data;
 public float Seconds=>data==null?0:data.duration;
}
[Serializable] public sealed class Library {
 public string profile;
 public Emote[] items;
 [NonSerialized] public int restoredTravel;
 public static string Key(string role)=>"characterbridge/actions/"+role.ToLowerInvariant()+".bundle";
 public static bool IsKey(string key){
  const string prefix="characterbridge/actions/";
  if(string.IsNullOrEmpty(key)||!key.StartsWith(prefix,StringComparison.Ordinal)||!key.EndsWith(".bundle",StringComparison.Ordinal))return false;
  var slug=key.Substring(prefix.Length);
  if(slug.Length<=7||slug.Length>87)return false;
  for(int i=0;i<slug.Length-7;i++)if(!char.IsLetterOrDigit(slug[i])&&slug[i]!='-'&&slug[i]!='_')return false;
  return true;
 }
#if CB_IL2CPP
 // Match Unity serialization. Never deserialize native pointers or playback state from a book.
 static readonly System.Text.Json.JsonSerializerOptions Fields=CreateFields();
 static System.Text.Json.JsonSerializerOptions CreateFields(){
  var resolver=new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver();
  resolver.Modifiers.Add(type=>{
   for(int i=type.Properties.Count-1;i>=0;i--)
    if(type.Properties[i].AttributeProvider is not System.Reflection.FieldInfo field||
       field.IsDefined(typeof(NonSerializedAttribute),false))type.Properties.RemoveAt(i);
  });
  return new(){IncludeFields=true,TypeInfoResolver=resolver};
 }
#endif
 public static Library Read(AssetBundle library)=>Read(library,null);
 public static Library Read(AssetBundle library,string localTravel)=>Read(library,localTravel,null);
 public static Library Read(AssetBundle library,string localTravel,string legacyTravel){
#if CB_IL2CPP
  var assets=library.LoadAllAssets(Il2CppInterop.Runtime.Il2CppType.Of<TextAsset>()).Select(x=>x.Cast<TextAsset>()).ToArray();
  var audio=library.LoadAllAssets(Il2CppInterop.Runtime.Il2CppType.Of<AudioClip>()).Select(x=>x.Cast<AudioClip>()).ToDictionary(a=>a.name);
  var catalog=System.Text.Json.JsonSerializer.Deserialize<Library>(assets.Single(t=>t.name=="Emotes").text,Fields);
#else
  var assets=library.LoadAllAssets<TextAsset>();
  var audio=library.LoadAllAssets<AudioClip>().ToDictionary(a=>a.name);
  var catalog=JsonUtility.FromJson<Library>(assets.Single(t=>t.name=="Emotes").text);
#endif
  if(catalog==null||string.IsNullOrWhiteSpace(catalog.profile)||catalog.items==null||catalog.items.Length>254)throw new InvalidDataException("Catalog profile");
  var names=new HashSet<string>();var ids=new HashSet<int>();var available=new Dictionary<string,ClipData>();
  var originals=Directory.Exists(localTravel)||Directory.Exists(legacyTravel)?new Dictionary<string,byte[]>():null;
  foreach(var track in assets)if(track.name!="Emotes"){
   byte[] bytes=track.bytes;
   ClipData.Decode(bytes,available,true);
   if(originals!=null&&bytes.Length>5&&bytes[4]==1){
    using var rd=new BinaryReader(new MemoryStream(bytes,5,bytes.Length-5));
    var id=rd.ReadString();
    if(available[id].bone.Length>0)originals[id]=bytes;
   }
  }
  int restored=0;
  foreach(var item in catalog.items){
   if(item==null||item.id<1||item.id>254||!ids.Add(item.id)||!names.Add(item.clip)||string.IsNullOrWhiteSpace(item.name)||!available.TryGetValue(item.clip,out var data))
    throw new InvalidDataException("Invalid or duplicate action "+item?.id);
   bool FaceOK(ClipData f)=>f.shape.Length>0&&f.shape.Distinct().Count()==f.shape.Length&&
    f.shape.All(x=>x.EndsWith("_pose",StringComparison.Ordinal))&&f.weights.All(curve=>curve.All(x=>x>=0&&x<=100));
   if(data.bone.Length==0&&(!FaceOK(data)||data.travel!=null)||data.shape.Length>0&&!FaceOK(data)||data.bone.Distinct().Count()!=data.bone.Length)
    throw new InvalidDataException("Invalid channels "+item.clip);
   AudioClip sound=null;
   if(!string.IsNullOrWhiteSpace(item.audio)&&!audio.TryGetValue("Sound_"+item.audioHash,out sound))
    throw new InvalidDataException("Missing audio in action bundle "+item.name);
   if(data.bone.Length>0&&available.TryGetValue(item.clip+"_Face",out var face)){
    if(face.bone.Length==0&&face.frames==data.frames&&face.duration==data.duration&&face.travel==null&&FaceOK(face)){
     data.shape=face.shape;data.weights=face.weights;
    }else Debug.LogWarning("Skipping mismatched optional face "+item.clip);
   }
   AudioClip opening=null;
   if(!string.IsNullOrWhiteSpace(item.intro)&&!audio.TryGetValue("Sound_"+item.introHash,out opening))
    throw new InvalidDataException("Missing intro in action bundle "+item.name);
   if(item.props!=null&&item.props.Length>0){
    try{
     if(item.props.Length>12)throw new InvalidDataException("Excess props");
     foreach(var prop in item.props)prop.Load(library);
     data.props=item.props;
    }catch(Exception ex){Debug.LogWarning("CB PROP SKIP "+item.clip+" "+ex.Message);}
   }
   item.Bind(data,sound,opening);
   // Keep catalog identities and timing intact. Apply only visual travel.
   if(originals!=null&&originals.TryGetValue(item.clip,out var raw)&&TravelOverlay.Apply(data,raw,localTravel,legacyTravel))restored++;
  }
  catalog.restoredTravel=restored;
  if(restored>0)Debug.Log("CharacterBridge local travel tracks="+restored);
  return catalog;
 }
 public bool Targets(Profile p)=>profile==p.id||items!=null&&items.Any(item=>!item.IsIdle);
 bool InScope(Emote item,Profile p)=>!item.IsIdle||profile==p.id;
 public bool Compatible(Emote item,Profile p,Mesh mesh){
  if(!InScope(item,p))return false;
  foreach(string name in item.data.bone)if(!Array.Exists(p.joints,j=>j.source==name))return false;
  return item.data.bone.Length>0||(mesh&&item.data.shape.Any(x=>ExpressionMap.Supports(mesh,x)));
 }
 public static Emote[] Load(AssetBundle library,Profile profile,Dictionary<string,ClipData> clips){
  var catalog=Read(library);
  var scoped=catalog.items.Where(x=>!x.Retired&&catalog.InScope(x,profile)).ToArray();
  if(scoped.Any(x=>!catalog.Compatible(x,profile,null)||clips.ContainsKey(x.clip)))
   throw new InvalidDataException("Incompatible base catalog");
  foreach(var item in scoped)clips.Add(item.clip,item.data);
  return scoped;
 }
 // Clip names are local to a bundle. Slot IDs remain stable for wheel layouts and Fika.
 public static Emote[] Merge(Profile p,Mesh mesh,Dictionary<string,ClipData> clips,Emote[] builtIn,
   IEnumerable<KeyValuePair<string,Library>> books,Action<string> warn){
  var result=new List<Emote>(builtIn.Where(a=>!a.Retired));
  var entries=books.OrderBy(b=>b.Key.StartsWith("embedded/",StringComparison.Ordinal)?0:b.Key==Key(b.Value.profile)?1:2)
    .ThenBy(b=>b.Key,StringComparer.Ordinal)
    .SelectMany(b=>b.Value.items.Select(item=>new{book=b.Value,key=b.Key,item}))
    .OrderBy(e=>e.item.IsIdle).ToArray();
  // Reserve all authored IDs before resolving overlaps. Assign shared slots
  // before checking mesh support, so missing facial shapes cannot shift IDs.
  var reserved=new HashSet<int>(entries.Select(e=>e.item.id).Concat(builtIn.Select(e=>e.id)));
  var used=builtIn.ToDictionary(e=>e.id);
  var privateSlots=new HashSet<int>(entries.Where(e=>e.item.IsIdle).Select(e=>e.item.id));
  int spare=254;
  foreach(var e in entries){
   var item=e.item;
   if(!e.book.InScope(item,p))continue;
   if(used.TryGetValue(item.id,out var existing)||(!item.IsIdle&&privateSlots.Contains(item.id))){
    if(existing!=null&&existing.signature==item.signature&&existing.clip==item.clip){
     warn(e.key+" duplicate "+item.clip+" for "+p.id);continue;
    }
    while(spare>0&&reserved.Contains(spare))spare--;
    if(spare==0){warn(e.key+" no free slots for "+item.clip);continue;}
    warn(e.key+" slot "+item.id+" -> "+spare+" for "+p.id);
    item=item.Slot(spare--);
   }
   used[item.id]=item;
   // Keep its slot reserved during collision resolution so existing assignments
   // cannot silently start another action after upgrading.
   if(item.Retired)continue;
   if(!e.book.Compatible(item,p,mesh)){warn(e.key+" incompatible "+item.clip+" for "+p.id);continue;}
   clips.Add(e.key+"#"+item.id,item.data);
   result.Add(item);
  }
  return result.OrderBy(e=>e.id).ToArray();
 }

 public static Emote[] Legacy(Profile p,Dictionary<string,ClipData> clips){
  if(!string.IsNullOrEmpty(p.outfit?.action)&&clips.TryGetValue(p.outfit.action,out var old)){
   old.emoteId=p.outfit.actionId;
   var move=new Emote{id=old.emoteId,name=old.name,icon="dance",clip=old.name};
   move.Bind(old,null);return new[]{move};
  }
  return Array.Empty<Emote>();
 }
}
}
