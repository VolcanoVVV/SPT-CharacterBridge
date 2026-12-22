using System;
using System.Collections.Generic;
using System.IO;
namespace CharacterBridge {
 // Failed bundles may still be downloading. Retry a transient error once, then
 // require a changed fingerprint. Never replace a live Unity bundle in-place.
 internal sealed class RetryFiles {
  readonly Dictionary<string,(string path,uint crc,long size,long stamp,float due,int attempts)> cache=
    new Dictionary<string,(string,uint,long,long,float,int)>(StringComparer.OrdinalIgnoreCase);
  internal int Count=>cache.Count;
  internal void Loaded(string key)=>cache.Remove(key);
  internal bool Probe(string key,string path,uint crc,float now){
   var file=new FileInfo(path);
   long size=file.Exists?file.Length:-1,stamp=file.Exists?file.LastWriteTimeUtc.Ticks:0;
   int attempts=0;
   if(cache.TryGetValue(key,out var old)&&old.path==path&&old.crc==crc&&old.size==size&&old.stamp==stamp){
    if(now<old.due||old.attempts>=2)return false;
    attempts=old.attempts;
   }
   cache[key]=(path,crc,size,stamp,now+5,attempts+1);
   return size>0;
  }
 }
}
