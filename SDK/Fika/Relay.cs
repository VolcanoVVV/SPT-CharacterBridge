using System;
using System.Collections.Generic;
using BepInEx;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using UnityEngine;
namespace CharacterBridge.FikaSync {
public struct ClockV2:INetSerializable {
 public double sent,host;
 public void Serialize(NetDataWriter w){w.Put(sent);w.Put(host);}
 public void Deserialize(NetDataReader r){sent=r.GetDouble();host=r.GetDouble();}
}
public sealed class ClockMap {
 double best=double.MaxValue,stamp;
 public double offset;
 public bool Ready=>best<double.MaxValue;
 public void Observe(double sent,double host,double now){
  double rtt=now-sent;
  if(!(rtt>=0&&rtt<2&&host>=0&&host<1e10))return;
  if(now-stamp>30)best=double.MaxValue;
  if(rtt>best+.015)return;
  double sample=host-(sent+now)*.5;
  offset=Ready&&Math.Abs(sample-offset)<.25?offset*.7+sample*.3:sample;
  best=Math.Min(rtt,best);stamp=now;
 }
}
public struct DanceV3:INetSerializable {
 public DanceState state;
 public double age;
 public bool Valid=>state.actor>=0&&state.id>=0&&state.id<=254&&age>=-.5&&age<86400&&
   (!state.facing.HasValue||(state.facing.Value>=0&&state.facing.Value<=360))&&
   state.start>=-86400&&state.start<1e10&&(state.id==0||(state.key!=0&&state.run!=0&&state.leader>=0));
 public void Serialize(NetDataWriter w){
  w.Put(state.actor);w.Put(state.leader);w.Put((byte)state.id);w.Put(state.run);w.Put(state.key);w.Put(state.start);w.Put(age);w.Put(state.facing??-1f);
 }
 public void Deserialize(NetDataReader r){
  state.actor=r.GetInt();state.leader=r.GetInt();state.id=r.GetByte();state.run=r.GetUInt();state.key=r.GetUInt();state.start=r.GetDouble();age=r.GetDouble();
  float yaw=r.GetFloat();state.facing=yaw==-1f?(float?)null:yaw;
 }
}
// A follower can only join an existing group. Use the host's epoch even if the incoming timestamp disagrees.
public sealed class DanceRoom {
 struct Session {public DanceState dance;public double updated;}
 readonly Dictionary<int,Session> leaders=new Dictionary<int,Session>();
 public bool Accept(int sender,ref DanceV3 packet,double now){
  var s=packet.state;
  if(sender!=s.actor||!packet.Valid)return false;
  if(s.id==0){leaders.Remove(sender);return true;}
  bool known=leaders.TryGetValue(s.leader,out var current)&&now-current.updated<4.5&&current.dance.Matches(s);
  if(s.leader==sender){
   if(known)s.start=current.dance.start;
   else if(s.start==0||Math.Abs(now-s.start-packet.age)>.8)s.start=now-packet.age;
   leaders[sender]=new Session{dance=s,updated=now};
  }else{
   if(!known)return false;
   leaders.Remove(sender);s.start=current.dance.start;
  }
  packet.state=s;packet.age=now-s.start;
  return true;
 }
}
[BepInPlugin("com.volcano.characterbridge.fika","Volcano-CharacterBridge Fika","0.8.64")]
[BepInDependency("com.fika.core","2.4.2")]
[BepInDependency("com.volcano.characterbridge","0.8.68.33")]
public sealed partial class Relay:BaseUnityPlugin {
 IFikaNetworkManager net;
 ClockMap clock=new ClockMap();
 DanceRoom room=new DanceRoom();
 double probe;
 int probes;
 readonly Dictionary<int,double> recent=new Dictionary<int,double>();
 void Awake(){
  FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(Connected);
  FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(Disconnected);
  ActionBus.Publish+=Send;
 }
 void Connected(FikaNetworkManagerCreatedEvent e){
  if(ReferenceEquals(net,e.Manager))return;
  Clear();net=e.Manager;
  if(net is FikaServer){
   net.RegisterPacket<DanceV3,NetPeer>(OnServer);
   net.RegisterPacket<ClockV2,NetPeer>(Echo);
  }else{
   net.RegisterPacket<DanceV3>(OnClient);net.RegisterPacket<ClockV2>(Reply);
  }
  try{SetupBody();}catch(Exception e1){Logger.LogWarning("Body relay disabled: "+e1.Message);}
  Logger.LogInfo("CharacterBridge body v1 + dance v3 "+net.GetType().Name);
 }
 void Update(){
  try{PollBodies();}catch(Exception ex){ResetRoom();registeredBody=false;Logger.LogWarning("Body relay paused: "+ex.Message);}
  var me=net?.CoopHandler?.MyPlayer;
  if(!me)return;
  ActionBus.LocalId=me.NetId;
  if(net is FikaServer||ActionBus.Now<probe)return;
  var q=new ClockV2{sent=ActionBus.Now};
  probe=q.sent+(probes++<5?.5:6);
  net.SendData(ref q,DeliveryMethod.Unreliable,false);
 }
 void Echo(ClockV2 q,NetPeer peer){
  if(peer==null||!peer.Player||!(q.sent>=0&&q.sent<1e10))return;
  q.host=ActionBus.Now;net.SendDataToPeer(ref q,DeliveryMethod.Unreliable,peer);
 }
 void Reply(ClockV2 q){clock.Observe(q.sent,q.host,ActionBus.Now);}
 void Send(DanceState state){
  var me=net?.CoopHandler?.MyPlayer;
  if(!me)return;
  double now=ActionBus.Now;
  if(state.actor==state.leader)state.leader=me.NetId;
  state.actor=me.NetId;
  var p=new DanceV3{state=state,age=state.id==0?0:now-state.start};
  if(net is FikaServer){
   if(!room.Accept(me.NetId,ref p,now))return;
  }else p.state.start=clock.Ready&&state.id!=0?state.start+clock.offset:0;
  if(p.Valid)net.SendData(ref p,DeliveryMethod.ReliableOrdered,false);
 }
 void OnServer(DanceV3 p,NetPeer peer){
  var from=peer?.Player;
  if(!from||!p.Valid||p.state.actor!=from.NetId||!(net is FikaServer server))return;
  double now=ActionBus.Now;
  if(p.state.id!=0&&recent.TryGetValue(from.NetId,out var last)&&now-last<.08)return;
  if(!room.Accept(from.NetId,ref p,now))return;
  recent[from.NetId]=now;
  ActionBus.Receive(from,p.state);
  server.SendData(ref p,DeliveryMethod.ReliableOrdered,peer);
 }
 void OnClient(DanceV3 p){
  if(!p.Valid||net?.CoopHandler?.Players==null||!net.CoopHandler.Players.TryGetValue(p.state.actor,out var actor))return;
  p.state.start=clock.Ready?p.state.start-clock.offset:ActionBus.Now-p.age;
  ActionBus.Receive(actor,p.state);
 }
 void Disconnected(FikaNetworkManagerDestroyedEvent e)=>Clear();
 void Clear(){
  ResetRoom();registeredBody=false;epoch=0;
  var previous=net;net=null;recent.Clear();clock=new ClockMap();room=new DanceRoom();probe=0;probes=0;ActionBus.Reset();
  if(previous!=null)try{previous.UnregisterPacket<DanceV3>();previous.UnregisterPacket<ClockV2>();previous.UnregisterPacket<BodyV1>();}catch(Exception ex){Logger.LogWarning(ex.Message);}
 }
 void OnDestroy(){
  FikaEventDispatcher.UnsubscribeEvent<FikaNetworkManagerCreatedEvent>(Connected);
  FikaEventDispatcher.UnsubscribeEvent<FikaNetworkManagerDestroyedEvent>(Disconnected);
  ActionBus.Publish-=Send;Clear();
 }
}
}
