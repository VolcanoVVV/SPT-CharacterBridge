using System;
using System.Collections.Generic;
using EFT;

namespace CharacterBridge {
// No Fika references in the mandatory plugin. The optional adapter may
// authorize a proposal, but cannot write to an actor or its equipment.
public static class BodyLink {
 public struct Request {
  public uint signature;
  public int size;
  public bool ready;
 }
 struct Lease {public uint signature;public int size;public bool allow,host;public double until;}
 static readonly Dictionary<Player,Request> candidates=new Dictionary<Player,Request>();
 static readonly Dictionary<Player,Lease> leases=new Dictionary<Player,Lease>();
 public static bool Query(Player actor,out Request request)=>candidates.TryGetValue(actor,out request);
 public static bool Offer(Player actor,uint signature,int size,bool allow,bool host=false){
  if(!actor||signature==0||size<650||size>1350||!Query(actor,out var r)||signature!=r.signature)return false;
  bool ok=r.ready&&r.size==size;
  leases[actor]=new Lease{signature=signature,size=size,host=host,allow=allow&&ok,until=UnityEngine.Time.unscaledTimeAsDouble+1.2};
  return ok;
 }
 public static void Revoke(Player actor){if(!ReferenceEquals(actor,null))leases.Remove(actor);}
 public static void Disconnect()=>leases.Clear();
 internal static void Clear(){Disconnect();candidates.Clear();}
 internal static void Rebinding(Player actor){
  candidates.Remove(actor);
  if(leases.TryGetValue(actor,out var item)){item.allow=false;leases[actor]=item;}
 }
 internal static void Forget(Player p){
  if(ReferenceEquals(p,null))return;
  candidates.Remove(p);Revoke(p);
 }
 internal static bool Review(Player actor,Request local,out int size){
  candidates[actor]=local;size=0;
  if(!leases.TryGetValue(actor,out var approval)||approval.signature!=local.signature||approval.until<=UnityEngine.Time.unscaledTimeAsDouble)return false;
  if(!approval.host)size=approval.size;
  return approval.allow&&local.ready&&approval.size==local.size;
 }
 internal static uint Signature(string profile,string role,uint crc,float stature){
  unchecked{
   uint hash=2166136261;
   foreach(char c in profile)hash=(hash^c)*16777619;
   hash=(hash^0u)*16777619;
   foreach(char c in role)hash=(hash^c)*16777619;
   hash=((hash^crc)*16777619^(uint)Math.Round(stature*10000))*16777619;
   return hash==0?1u:hash;
  }
 }
}
}
