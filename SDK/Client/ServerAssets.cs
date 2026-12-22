using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class Plugin {
 readonly HashSet<string> loadedPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 float manifestCheck;
 int previousCount=-1;
 readonly RetryFiles retryFiles=new RetryFiles();
 double lastLoadMs;
 void CheckManifest(){
  if(Time.unscaledTime<manifestCheck)return;
  manifestCheck=Time.unscaledTime+2;
  var index=SptContent.Index;
  if(index.IsEmpty)return;
  if(retryFiles.Count==0&&previousCount==index.Count)return;
  previousCount=index.Count;
  long start=System.Diagnostics.Stopwatch.GetTimestamp();
  int before=loadedPaths.Count;
  foreach(var kv in index.Rows()){
   string key=kv.Key;
   if(!CharacterAsset.IsKey(key)||loadedPaths.Contains(key))continue;
   AssetBundle bundle=null;
   try{
    var path=kv.Path();
    if(!retryFiles.Probe(key,path,kv.Crc,Time.unscaledTime)){
     if(notices.Add(key))Logger.LogWarning("Waiting for SPT cache or local mod "+key);
     continue;
    }
    bundle=AssetBundle.LoadFromFile(path);
    if(!bundle)throw new InvalidDataException("Invalid character bundle");
    if(!CharacterAsset.LocalRenderer(bundle)&&!sharedRenderer)
     sharedRenderer=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Info.Location),"characterbridge-render.bundle"));
    var p=CharacterAsset.Read(bundle,key);
    if(packs.Any(x=>string.Equals(x.p.id,p.id,StringComparison.OrdinalIgnoreCase)||x.p.selectors.Intersect(p.selectors).Any()||x.p.firstPerson==p.firstPerson))throw new Exception("CB401 duplicate role ID or host selector");
    var prefab=bundle.LoadAllAssets<GameObject>().Single();
    var skin=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
    var portrait=CharacterAsset.ResolveRenderer(p,bundle,sharedRenderer,skin);
    var templates=skin.sharedMaterials;
    var role=p.art.role;
    if(role!=null && packs.Any(x=>x.p.art.role?.label==role.label))
     throw new InvalidDataException("CB402 duplicate workshop label");
    var clips=ClipData.Load(bundle);
    var bindings=new RoleBindings(Config,p.id,role,skin.sharedMesh);
    bindings.BindUpperContact(Config,p,skin.sharedMesh);
    bindings.BindOptics(Config,p);
    Logger.LogInfo($"Eyes {p.id} source={p.optics.origin} shadow={p.optics.shadow} default={p.optics.opacity:F3} iris={p.optics.Has(EyePart.Iris)} receiver={p.optics.lids?.Ready} mixed={p.optics.lids?.Mixed}");
    bindings.Sync(templates,null,true);
    Logger.LogInfo($"Renderer {p.id} / {(role==null?"shared":"embedded")} / {portrait.name}");
    packs.Add(new Pack{receivesWeather=templates[0].GetTag("CBWeather",false,"")=="1",bundleCrc=kv.Crc,bindings=bindings,mesh=skin.sharedMesh,clips=clips,templates=templates,p=p,match=new Matcher(p),bundle=bundle,model=prefab,portrait=portrait});
    roster.Register(p);seedRoster=true;
    bundle=null;loadedPaths.Add(key);retryFiles.Loaded(key);next=0;
    bindings.Expose(p);
    CompatibilityRecord(key,p.package,null);
    PortraitLog("ready "+p.id);
    Logger.LogInfo($"SPT portrait ready {p.id} / {key} / CRC {kv.Crc:X8}");
   }catch(Exception ex){if(bundle)bundle.Unload(true);CompatibilityRecord(key,null,ex.Message);PortraitLog("asset skipped "+key+" "+ex.Message);Logger.LogError($"Skipped {key}: {ex.Message}");}
  }

  if(before!=loadedPaths.Count)lastLoadMs=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
 }
}
}
