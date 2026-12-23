using Pack=CharacterBridge.WorkshopRuntime.CharacterModel;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class DancePlugin {
 readonly Dictionary<string,(AssetBundle bundle,Library catalog)> books=new Dictionary<string,(AssetBundle,Library)>();
 RoleDiscovery actionFiles;
 AssetBundleCreateRequest loading;
 RoleDiscovery.FileStamp loadingStamp;
 string loadingKey;
 int scanned=-1,previousModels=-1;
 float nextRetry;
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
  foreach(var cached in catalogs.Values)cached.loadedBooks=-1;
 }
 int catalogRevision=-1;
 // Never wait for a bundle in the wheel, input handler or camera callbacks.
 // Check the raw SPT CRC off-thread, then admit only one Unity request at a time.
 void ReleasePendingBook(){
  var pending=loading;
  loading=null;
  if(pending==null)return;
  var book=pending.assetBundle;
  if(book)book.Unload(true);
 }
 void ScanActions(){
  actionFiles.Tick();
  if(loading!=null){
   if(!loading.isDone)return;
   FinishBook();
   scanned=-1;
   return;
  }
  if(actionFiles.HasVerified&&(scanned!=actionFiles.Revision||
     retryFiles.Count!=0&&Time.unscaledTime>=nextRetry)){
   var entries=actionFiles.Entries();
   while(entries.MoveNext()){
    var (key,result)=entries.Current;
    if(!result.Ready||books.ContainsKey(key))continue;
    var stamp=result.File;
    try{
     if(!retryFiles.Probe(key,stamp.Path,stamp.Crc,Time.unscaledTime)||
        !RoleDiscovery.StillCurrent(key,stamp))continue;
     loadingKey=key;loadingStamp=stamp;
     loading=AssetBundle.LoadFromFileAsync(stamp.Path)??throw new IOException("Cannot load "+key);
     return;
    }catch(Exception error){Log.LogWarning("Action request "+key+" / "+error.Message);}
   }
   scanned=actionFiles.Revision;
   nextRetry=Time.unscaledTime+5;
  }
  if(previousModels!=packs.Count||catalogRevision!=books.Count+packs.Count)RebuildCatalogs();
 }
 void FinishBook(){
  string key=loadingKey;
  AssetBundle book=null;
  var request=loading;
  loading=null;
  try{
   book=request.assetBundle;
   if(!book||!RoleDiscovery.StillCurrent(key,loadingStamp))
    throw new InvalidDataException("Missing or changed action library");
   var travel=Path.Combine(Path.GetDirectoryName(Location),"Travel");
   var legacy=Path.Combine(Path.GetDirectoryName(typeof(BridgePlugin).Assembly.Location),"Travel");
   var catalog=Library.Read(book,travel,legacy);
   books.Add(key,(book,catalog));
   book=null;
   retryFiles.Loaded(key);
   Log.LogInfo($"Action library ready {key} items={catalog.items.Length} travel={catalog.restoredTravel}");
  }catch(Exception ex){Log.LogWarning("Skipping optional actions "+key+" / "+ex.Message);}
  finally{if(book)book.Unload(true);}
 }
 void RebuildCatalogs(){
  previousModels=packs.Count;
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
