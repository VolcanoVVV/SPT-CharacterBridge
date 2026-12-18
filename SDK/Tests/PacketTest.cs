using System;
using Fika.Core.Networking.LiteNetLib.Utils;
using com.volcano.characterbridge;
using com.volcano.characterbridge.FikaSync;

public static class PacketTest {
 static void Check(bool pass,string label){if(!pass)throw new Exception(label);}
 public static void Main(){
  var a=new NetPacketProcessor();var host=new NetPacketProcessor();var b=new NetPacketProcessor();
  var clockA=new ClockMap();var clockB=new ClockMap();var room=new DanceRoom();
  var time=new ClockV2{sent=40,host=100.045};
  var clockWriter=new NetDataWriter();time.Serialize(clockWriter);time=default;
  time.Deserialize(new NetDataReader(clockWriter.CopyData()));
  clockA.Observe(time.sent,time.host,40.09);
  clockB.Observe(215,100.015,215.03);
  clockB.Observe(220,104,222.5);
  Check(Math.Abs(clockA.offset-60)<1e-6&&Math.Abs(clockB.offset+115)<1e-6,"clock offsets");
  int received=0;DanceV3 last=default;double now=100.04;
  b.SubscribeNetSerializable<DanceV3>(p=>{received++;last=p;});
  host.SubscribeNetSerializable<DanceV3,int>((p,peer)=>{
   if(!room.Accept(peer,ref p,now))return;
   var w=new NetDataWriter();host.WriteNetSerializable(w,ref p);
   b.ReadAllPackets(new NetDataReader(w.CopyData()));
  });
  void Send(int peer,DanceState state,double age){
   var packet=new DanceV3{state=state,age=age};
   var w=new NetDataWriter();a.WriteNetSerializable(w,ref packet);
   host.ReadAllPackets(new NetDataReader(w.CopyData()),peer);
  }
  var leader=new DanceState{actor=7,leader=7,id=1,key=123,run=8,facing=312.5f,start=40.12+clockA.offset};
  Send(7,leader,-.12);
  Check(received==1&&last.state.id==1&&last.state.facing==312.5f,"start");
  now=101.5;var follower=leader.ForActor(11);follower.start=now;follower.facing=52.25f;
  Send(11,follower,0);
  Check(received==2&&last.state.Group==leader.Group&&Math.Abs(last.state.start-100.12)<1e-5,"join epoch");
  Check(last.state.facing==52.25f&&follower.WithEpoch(leader).facing==52.25f&&follower.WithEpoch(leader).start==leader.start,"facing vs group clock");
  double phase=216.5-(last.state.start-clockB.offset);
  Check(Math.Abs(phase-1.38)<1e-5,"late join drift");
  Console.WriteLine("SYNC PASS 90/30ms RTT, offset 60/-115 s, join at "+phase+" seconds");
  Send(6,leader,1);Send(7,leader,double.NaN);
  var bad=follower;bad.key++;Send(11,bad,1);bad.id=255;Send(11,bad,1);
  bad=leader;bad.start=double.PositiveInfinity;Send(7,bad,1);
  bad=leader;bad.facing=float.NaN;Send(7,bad,1);bad.facing=401;Send(7,bad,1);
  Console.WriteLine("FACING PASS leader, independent follower direction and shared epoch");
  Check(received==2,"reject wrong owner, identity, invalid time");
  Send(11,new DanceState{actor=11},0);
  Send(11,follower,0);Check(received==4,"independent leave and rejoin");
  Send(7,new DanceState{actor=7},0);Send(11,follower,0);Check(received==5&&last.state.id==0,"stop");
  leader.run=9;leader.id=2;leader.start=now;Send(7,leader,0);
  Send(11,follower,0);Check(received==6&&last.state.id==2,"new run");
  now+=5;Send(11,leader.ForActor(11),5);Check(received==6,"expired group");
  Console.WriteLine("PACKET PASS start, follow, stop, stale join, incompatible action, invalid sender");
 }
}
