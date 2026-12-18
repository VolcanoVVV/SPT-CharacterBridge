using System;
using System.Collections.Generic;
using Fika.Core.Networking.LiteNetLib.Utils;

namespace com.volcano.characterbridge.FikaSync {
// ReliableOrdered. Each host epoch belongs to one actor + rig + room membership.
// A peer may acknowledge or veto a host proposal, never propose a size.
public struct BodyV1:INetSerializable {
 public const byte Prepare=1,Accept=2,Reject=3,Commit=4,Cancel=5;
 public const uint Protocol=0x43420864;
 public uint version,epoch,round,signature;
 public int actor,size;
 public byte kind;
 public bool Valid=>version==Protocol&&epoch!=0&&round!=0&&actor>=0&&signature!=0&&
  size>=650&&size<=1350&&kind>=Prepare&&kind<=Cancel;
 public bool Matches(BodyV1 o)=>Valid&&o.Valid&&epoch==o.epoch&&signature==o.signature&&actor==o.actor&&size==o.size;
 public void Serialize(NetDataWriter w){
  w.Put(version);w.Put(epoch);w.Put(round);w.Put(signature);w.Put(actor);w.Put(size);w.Put(kind);
 }
 public void Deserialize(NetDataReader r){
  version=r.GetUInt();epoch=r.GetUInt();round=r.GetUInt();signature=r.GetUInt();
  actor=r.GetInt();size=r.GetInt();kind=r.GetByte();
 }
}
public sealed class BodyVote<T> {
 public BodyV1 packet;
 readonly Dictionary<T,(uint round,double time,bool ok)> replies=new Dictionary<T,(uint,double,bool)>();
 double sent;
 public BodyVote(int actor,uint signature,int size,uint epoch){
  packet=new BodyV1{version=BodyV1.Protocol,actor=actor,signature=signature,size=size,epoch=epoch,kind=BodyV1.Prepare};
 }
 public bool Ack(T peer,BodyV1 ack,double now){
  if(!packet.Matches(ack)||ack.round!=packet.round||now<sent||now-sent>.85||
     (ack.kind!=BodyV1.Accept&&ack.kind!=BodyV1.Reject))return false;
  if(replies.TryGetValue(peer,out var old)&&old.round>=ack.round)return false;
  replies[peer]=(ack.round,now,ack.kind==BodyV1.Accept);return true;
 }
 public bool Ready(List<T> peers,double now){
  foreach(var peer in peers)
   if(!replies.TryGetValue(peer,out var entry)||!entry.ok||entry.time>now||now-entry.time>.8)return false;
  return true;
 }
 public BodyV1 Next(bool commit,double now){
  sent=now;packet.kind=commit?BodyV1.Commit:BodyV1.Prepare;packet.round++;return packet;
 }
}
// A commit must follow an acknowledged prepare with the same identity.
public sealed class BodyReceiver {
 BodyV1 last;
 bool prepared;
 public bool Read(BodyV1 p,bool compatible,out bool apply){
  apply=false;
  if(!p.Valid||p.kind==BodyV1.Accept||p.kind==BodyV1.Reject||p.epoch<last.epoch||
     p.epoch==last.epoch&&(p.round<=last.round||!p.Matches(last)))return false;
  apply=compatible&&prepared&&last.Matches(p)&&p.kind==BodyV1.Commit;
  last=p;prepared=compatible&&p.kind!=BodyV1.Cancel&&(p.kind==BodyV1.Prepare||apply);
  return true;
 }
}
}
