using Pack=CharacterBridge.WorkshopRuntime.CharacterModel;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class DancePlugin {
 readonly Dictionary<string,(AssetBundle bundle,Library catalog)> books=new Dictionary<string,(AssetBundle,Library)>();
 readonly HashSet<string> loadedPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 float manifestCheck;
 int previousCount=-1,previousModels=-1;
 readonly RetryFiles retryFiles=new RetryFiles();
 readonly HashSet<string> notices=new HashSet<string>();
 sealed class Actions {
  public int loadedBooks=-1;
  public Emote[] builtIn;
  public Dictionary<string,ClipData> clips;
  public readonly Emote[] byId=new Emote[255];
  Emote[] list;
  public Emote[] moves {
   get=>list;
   set{list=value;Array.Clear(byId,0,byId.Length);foreach(var move in value)if(move.id>0&&move.id<byId.Length)byId[move.id]=move;}
  }
 }
 readonly Dictionary<Pack,Actions> catalogs=new Dictionary<Pack,Actions>();
 Actions Catalog(Pack model){
  if(catalogs.TryGetValue(model,out var found))return found;
  var legacy=model==hostActions?Array.Empty<Emote>():Library.Legacy(model.p,model.clips);
  var actions=new Actions{builtIn=legacy,moves=legacy,clips=model.clips};
  catalogs.Add(model,actions);
  return actions;
 }
 void IPerformance.Attach(WorkshopRuntime.RolePose layer){
  try{layer.view.AddActions(Catalog(layer.source).clips);}catch(Exception e){Note(e);}
 }
 void IPerformance.Forget(Pack pack){
  catalogs.Remove(pack);
  if(selectedPack==pack){
   ReleaseWheel(true);
   DisposeActionPreview();
   selectedPack=null;
   wheel=null;
   if(previewOnly)EndDance();
  }
  catalogRevision=previousModels=-1;
 }
 int catalogRevision=-1;
 void ScanActions(){
  if(Time.unscaledTime<manifestCheck&&previousModels==packs.Count)return;
  previousModels=packs.Count;
  manifestCheck=Time.unscaledTime+2;
  var index=SptContent.Index;
  int count=index.Count;
  if(retryFiles.Count==0&&previousCount==count&&catalogRevision==books.Count+packs.Count)return;
  previousCount=count;
  foreach(var key in index.Keys.Where(Library.IsKey).OrderBy(x=>x,StringComparer.Ordinal)){
   if(loadedPaths.Contains(key)||!index.TryGet(key,out var row))continue;
   AssetBundle book=null;
   try{
    string path=row.Path();
    if(!retryFiles.Probe(key,path,row.Crc,Time.unscaledTime))continue;
    book=AssetBundle.LoadFromFile(path);
    if(!book)throw new InvalidDataException("Missing action library");
    var pluginFolder=Path.GetDirectoryName(Location);
    var travel=Path.Combine(pluginFolder,"Travel");
    if(!Directory.Exists(travel))travel=Path.Combine(Path.GetDirectoryName(typeof(BridgePlugin).Assembly.Location),"Travel");
    var catalog=Library.Read(book,travel);
    books.Add(key,(book,catalog));book=null;loadedPaths.Add(key);retryFiles.Loaded(key);
   }catch(Exception ex){Log.LogWarning("Skipping optional actions "+key+" / "+ex.Message);}
   finally{if(book)book.Unload(true);}
  }
  if(catalogRevision==books.Count+packs.Count)return;
  var libraries=books.Select(x=>new KeyValuePair<string,Library>(x.Key,x.Value.catalog)).ToList();
  foreach(var source in packs){
   var embedded=Catalog(source).builtIn;
   if(embedded.Length>0)
    libraries.Add(new KeyValuePair<string,Library>("embedded/"+source.p.id,new Library{profile=source.p.id,items=embedded}));
  }
  UpdateHostLibrary(libraries);
  foreach(var pack in packs){
   var actions=Catalog(pack);
   if(actions.loadedBooks==books.Count+packs.Count)continue;
   var clips=new Dictionary<string,ClipData>(pack.clips);
   var moves=Library.Merge(pack.p,pack.mesh,clips,Array.Empty<Emote>(),libraries,
    msg=>{if(notices.Add(msg))Log.LogWarning(msg);});
   actions.moves=moves;actions.clips=clips;actions.loadedBooks=books.Count+packs.Count;
   foreach(var pair in core.targets)if(pair.rig.P==pack.p)pair.view.AddActions(clips);
   Log.LogInfo($"Wheel catalog {pack.p.id} count={moves.Length} books={books.Count}");
  }
  catalogRevision=books.Count+packs.Count;
 }
}
}
