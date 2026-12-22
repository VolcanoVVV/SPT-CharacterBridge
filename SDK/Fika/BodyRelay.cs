using System;
using System.Collections.Generic;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;

namespace CharacterBridge.FikaSync {
public sealed partial class Relay {
 readonly Dictionary<int,BodyVote<NetPeer>> votes=new Dictionary<int,BodyVote<NetPeer>>();
 readonly Dictionary<int,BodyReceiver> inbox=new Dictionary<int,BodyReceiver>();
 readonly List<NetPeer> peers=new List<NetPeer>();
 readonly HashSet<NetPeer> members=new HashSet<NetPeer>();
 readonly List<int> stale=new List<int>();
 uint epoch;
 double due;
 bool registeredBody;
 void SetupBody(){
  if(net is FikaServer)net.RegisterPacket<BodyV1,NetPeer>(OnVote);
  else net.RegisterPacket<BodyV1>(OnProposal);
  registeredBody=true;
 }
 void ResetRoom(){
  votes.Clear();inbox.Clear();members.Clear();peers.Clear();due=0;
  BodyLink.Disconnect();
 }
 void OnVote(BodyV1 p,NetPeer sender){
  if(!registeredBody||sender==null||!members.Contains(sender)||!sender.Player||
     !votes.TryGetValue(p.actor,out var vote)||!vote.Ack(sender,p,UnityEngine.Time.unscaledTimeAsDouble))return;
  if(p.kind==BodyV1.Reject)due=0;
 }
 void OnProposal(BodyV1 p){
  if(!registeredBody||net is FikaServer||!p.Valid||net?.CoopHandler?.Players==null||
    !net.CoopHandler.Players.TryGetValue(p.actor,out var actor)||!actor)return;
  if(!inbox.TryGetValue(p.actor,out var receiver))inbox[p.actor]=receiver=new BodyReceiver();
  bool compatible=BodyLink.Query(actor,out var request)&&request.signature==p.signature&&request.ready&&request.size==p.size;
  if(!receiver.Read(p,compatible,out var apply))return;
  BodyLink.Revoke(actor);
  if(p.kind==BodyV1.Cancel)return;
  bool ready=BodyLink.Offer(actor,p.signature,p.size,apply);
  p.kind=ready&&(p.kind==BodyV1.Prepare||apply)?BodyV1.Accept:BodyV1.Reject;
  net.SendData(ref p,DeliveryMethod.ReliableOrdered,false);
 }
 void CancelVote(int id){
  var vote=votes[id];
  var msg=vote.Next(false,UnityEngine.Time.unscaledTimeAsDouble);msg.kind=BodyV1.Cancel;
  if(net.CoopHandler.Players.TryGetValue(id,out var actor))BodyLink.Revoke(actor);
  votes.Remove(id);
  if(peers.Count>0)net.SendData(ref msg,DeliveryMethod.ReliableOrdered,false);
 }
 void PollBodies(){
  if(!registeredBody||!(net is FikaServer server))return;
  if(server.NetServer==null||net.CoopHandler?.Players==null){ResetRoom();return;}
  var transport=server.NetServer;
  peers.Clear();transport.GetConnectedPeers(peers);
  if(!members.SetEquals(peers)||peers.Count!=transport.ConnectedPeersCount){
   foreach(var item in votes.Values){
    var packet=item.Next(false,UnityEngine.Time.unscaledTimeAsDouble);packet.kind=BodyV1.Cancel;
    foreach(var peer in peers)if(members.Contains(peer))net.SendDataToPeer(ref packet,DeliveryMethod.ReliableOrdered,peer);
   }
   votes.Clear();members.Clear();BodyLink.Disconnect();due=0;
   if(peers.Count!=transport.ConnectedPeersCount)return;
   foreach(var peer in peers)members.Add(peer);
  }
  double now=UnityEngine.Time.unscaledTimeAsDouble;
  if(now<due)return;
  due=now+.32;
  var actors=net.CoopHandler.Players;
  stale.Clear();
  foreach(var row in votes){
   var packet=row.Value.packet;
   if(!actors.TryGetValue(row.Key,out var a)||!a||!BodyLink.Query(a,out var x)||!x.ready||
      x.signature!=packet.signature||x.size!=packet.size)stale.Add(row.Key);
  }
  foreach(int id in stale)CancelVote(id);
  foreach(var row in actors){
   var a=row.Value;
   if(!a||row.Key<0||!BodyLink.Query(a,out var x)||!x.ready)continue;
   if(!votes.TryGetValue(row.Key,out var vote)){
    vote=new BodyVote<NetPeer>(row.Key,x.signature,x.size,++epoch);
    votes.Add(row.Key,vote);
   }
   bool commit=vote.Ready(peers,now);
   var p=vote.Next(commit,now);
   BodyLink.Offer(a,p.signature,p.size,commit,true);
   if(peers.Count>0)net.SendData(ref p,DeliveryMethod.ReliableOrdered,false);
  }
 }
}
}
