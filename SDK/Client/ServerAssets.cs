using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 readonly Dictionary<string,(AssetBundle bundle,Library catalog)> books=new Dictionary<string,(AssetBundle,Library)>();
 readonly HashSet<string> loadedPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 float manifestCheck;
 int previousCount=-1;
 bool pendingFile;
 void CheckManifest(){
  if(Time.unscaledTime<manifestCheck)return;
  manifestCheck=Time.unscaledTime+2;
  var index=SptContent.Index;
  if(index.IsEmpty)return;
  if(!pendingFile&&previousCount==index.Count)return;
  previousCount=index.Count;pendingFile=false;
  foreach(var kv in index.Rows()){
   string key=kv.Key;
   if(!CharacterAsset.IsKey(key)||loadedPaths.Contains(key))continue;
   AssetBundle bundle=null;
   try{
    var path=kv.Path();
    if(!File.Exists(path)){
     pendingFile=true;
     if(notices.Add(key))Logger.LogWarning("Waiting for SPT cache or local mod "+key);
     continue;
    }
    bundle=AssetBundle.LoadFromFile(path);
    if(!bundle)throw new InvalidDataException("Invalid character bundle");
    if(!CharacterAsset.LocalRenderer(bundle)&&!sharedRenderer)
     sharedRenderer=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Info.Location),"characterbridge-render.bundle"));
    var p=CharacterAsset.Read(bundle,key);
    if(packs.Any(x=>x.p.id==p.id||x.p.selectors.Intersect(p.selectors).Any()||x.p.firstPerson==p.firstPerson))throw new Exception("Conflicting profile or host selector");
    var prefab=bundle.LoadAllAssets<GameObject>().Single();
    var skin=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
    var portrait=CharacterAsset.ResolveRenderer(p,bundle,sharedRenderer,skin);
    var templates=skin.sharedMaterials;
    var role=p.art.role;
    if(role!=null && packs.Any(x=>x.p.art.role?.label==role.label))
     throw new InvalidDataException("Duplicate role settings label");
    var clips=ClipData.Load(bundle);
    var moves=Library.Legacy(p,clips);
    var bindings=new RoleBindings(Config,p.id,role,skin.sharedMesh);
    bindings.BindUpperContact(Config,p,skin.sharedMesh);
    bindings.BindOptics(Config,p);
    Logger.LogInfo($"Eyes {p.id} source={p.optics.origin} shadow={p.optics.shadow} default={p.optics.opacity:F3} iris={p.optics.Has(EyePart.Iris)} receiver={p.optics.lids?.Ready} mixed={p.optics.lids?.Mixed}");
    bindings.Sync(templates,null,true);
    Logger.LogInfo($"Renderer {p.id} / {(role==null?"shared":"embedded")} / {portrait.name}");
    packs.Add(new Pack{bundleCrc=kv.Crc,bindings=bindings,mesh=skin.sharedMesh,baseClips=clips,builtIn=moves,moves=moves,clips=clips,templates=templates,p=p,match=new Matcher(p),bundle=bundle,model=prefab,portrait=portrait});
    roster.Register(p);seedRoster=true;
    bundle=null;loadedPaths.Add(key);next=0;
    PortraitLog("ready "+p.id);
    Logger.LogInfo($"SPT portrait ready {p.id} / {key} / CRC {kv.Crc:X8}");
   }catch(Exception ex){if(bundle)bundle.Unload(true);loadedPaths.Add(key);PortraitLog("asset skipped "+key+" "+ex.Message);Logger.LogError($"Skipped {key}: {ex.Message}");}
  }

  foreach(var key in index.Keys.Where(Library.IsKey).OrderBy(x=>x,StringComparer.Ordinal)){
   if(loadedPaths.Contains(key)||!index.TryGet(key,out var row))continue;
   AssetBundle book=null;
   try{
    string path=row.Path();
    if(!File.Exists(path)){pendingFile=true;continue;}
    book=AssetBundle.LoadFromFile(path);
    if(!book)throw new InvalidDataException("Missing action library");
    var pluginFolder=Path.GetDirectoryName(Info.Location);
    var catalog=Library.Read(book,string.IsNullOrEmpty(pluginFolder)?null:Path.Combine(pluginFolder,"Travel"));
    books.Add(key,(book,catalog));book=null;loadedPaths.Add(key);
   }catch(Exception ex){loadedPaths.Add(key);Logger.LogWarning("Skipping optional actions "+key+" / "+ex.Message);}
   finally{if(book)book.Unload(true);}
  }
  var libraries=books.Select(x=>new KeyValuePair<string,Library>(x.Key,x.Value.catalog)).ToList();
  foreach(var source in packs)if(source.builtIn.Length>0)
   libraries.Add(new KeyValuePair<string,Library>("embedded/"+source.p.id,new Library{profile=source.p.id,items=source.builtIn}));
  UpdateHostLibrary(libraries);
  foreach(var pack in packs){
   if(pack.loadedBooks==books.Count+packs.Count)continue;
   var clips=new Dictionary<string,ClipData>(pack.baseClips);
   var moves=Library.Merge(pack.p,pack.mesh,clips,Array.Empty<Emote>(),libraries,
    msg=>{if(notices.Add(msg))Logger.LogWarning(msg);});
   pack.moves=moves;pack.clips=clips;pack.loadedBooks=books.Count+packs.Count;
   foreach(var pair in layers)if(pair.Key.P==pack.p)pair.Value.view.AddActions(clips);
   Logger.LogInfo($"Wheel catalog {pack.p.id} count={moves.Length} books={books.Count}");
  }
 }
}
}