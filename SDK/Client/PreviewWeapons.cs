using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace CharacterBridge {
// A snapshot belongs to one preview actor. Cloning equipment may regenerate
// every item ID. Include occupied slots even when their models are suppressed.
internal sealed class PreviewWeapons {
 internal enum Mount { None, Sling, Back, Holster, Extra }
 internal enum Match { None, Instance, Source, UniqueTemplate, SinglePrimary }
 internal readonly struct Key {
  internal readonly string id,template;
  internal readonly Mount source;
  internal readonly bool rifle;
  internal Key(string id,string template,Mount source=Mount.None,bool rifle=true){
   this.id=id;this.template=template;this.source=source;this.rifle=rifle;
  }
  internal bool Known=>!string.IsNullOrEmpty(id);
  internal bool Same(Key other)=>Known&&string.Equals(id,other.id,StringComparison.Ordinal);
  internal bool Like(Key other)=>Known&&other.Known&&rifle==other.rifle&&!string.IsNullOrEmpty(template)&&
    string.Equals(template,other.template,StringComparison.Ordinal);
 }
 internal struct Loadout {
  internal Key sling,back,holster;
  internal bool complete;
  internal int Primaries=>(sling.Known?1:0)+(back.Known?1:0);
  internal Key At(Mount m)=>m==Mount.Sling?sling:m==Mount.Back?back:m==Mount.Holster?holster:default;
  internal Mount Resolve(Key hand,bool twoHanded,out Match match){
   match=Match.Instance;
   if(hand.Same(sling))return Mount.Sling;
   if(hand.Same(back))return Mount.Back;
   if(hand.Same(holster))return Mount.Holster;
   match=Match.None;
   if(!complete)return Mount.None;
   if(hand.Like(At(hand.source))){match=Match.Source;return hand.source;}
   // A template alone cannot select one of two identical guns.
   if(hand.rifle&&hand.Like(sling)!=hand.Like(back)){
    match=Match.UniqueTemplate;return hand.Like(sling)?Mount.Sling:Mount.Back;
   }
   if(!hand.Known&&twoHanded&&Primaries==1&&(sling.rifle||back.rifle)){
    match=Match.SinglePrimary;return sling.Known?Mount.Sling:Mount.Back;
   }
   return Mount.None;
  }
  internal bool Hide(Mount mount,Key model,Key hand,Mount selected,bool stowed){
   if(stowed||mount==Mount.None)return false;
   if(mount==Mount.Extra)return complete&&Primaries==1&&(selected==Mount.Sling||selected==Mount.Back);
   if(hand.Same(model))return true;
   if(selected==Mount.None)return false;
   if(mount==selected)return !model.Known||model.Same(At(mount))||model.Like(At(mount));
   // A stale visual may still occupy the other, empty back attachment.
   return complete&&Primaries==1&&selected!=Mount.Holster&&mount!=Mount.Holster&&
          !At(mount).Known&&(!model.Known||model.Like(At(selected)));
  }
 }
 // Extra roots have no slot identity. Never match names, child attachments,
 // a shared parent, or a different preview actor.
 internal static bool ExtraRoot(Transform anchor,Transform hand,Transform item,GameObject original,GameObject other){
  return anchor&&hand&&item&&original&&original==other&&item.gameObject.activeInHierarchy&&
   hand.IsChildOf(anchor)&&item.IsChildOf(anchor)&&!item.IsChildOf(hand)&&!hand.IsChildOf(item);
 }
 sealed class Entry {
  public Transform parent;
  public Key key;
 }
 readonly ConditionalWeakTable<Transform,Entry> entries=new ConditionalWeakTable<Transform,Entry>();
 internal void Record(Transform hand,Key key){
  if(!hand)return;
  entries.Remove(hand);
  if(hand.parent&&key.Known)entries.Add(hand,new Entry{parent=hand.parent,key=key});
 }
 internal Key InHand(Transform hand){
  if(!hand||!hand.gameObject.activeInHierarchy||!entries.TryGetValue(hand,out var entry))return default;
  return entry.parent&&hand.parent==entry.parent?entry.key:default;
 }
}
}
