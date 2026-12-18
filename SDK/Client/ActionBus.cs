using System;
using System.Collections.Generic;
using UnityEngine;
using EFT;
namespace com.volcano.characterbridge {
public struct DanceState {
 public int actor,leader,id;
 public uint run,key;
 public double start;
 public float? facing;
 public DanceState WithEpoch(DanceState source){var s=this;s.start=source.start;return s;}
 public ulong Group=>((ulong)(uint)leader<<32)|run;
 public bool Matches(DanceState s)=>run!=0&&Group==s.Group&&id==s.id&&key==s.key;
 public DanceState ForActor(int player){var s=this;s.actor=player;return s;}
 public bool Compatible(Emote move)=>move!=null&&move.id==id&&move.signature==key;
}
public static class ActionBus {
 public static event Action<DanceState> Publish;
 public static int LocalId=-1;
 public static double Now=>Time.unscaledTimeAsDouble;
 public static DanceState Playing {get;private set;}
 public static int Current=>Playing.id;
 public static bool Active=>Current!=0;
 public static bool Preview {get;private set;}
 public static bool HasPeers=>remotes.Count>0;
 public static bool Following=>Active&&!Preview&&Playing.actor!=Playing.leader;
 static bool displayOnly;
 static uint serial=1;
 static double next;
 struct Remote {public DanceState state;public double expiry;}
 static readonly Dictionary<Player,Remote> remotes=new Dictionary<Player,Remote>();
 static readonly List<Player> expired=new List<Player>();
 public static void Reset(){remotes.Clear();expired.Clear();Playing=default;Preview=false;displayOnly=false;LocalId=-1;}
 public static void Receive(Player actor,DanceState state){
  if(!actor||actor.IsYourPlayer)return;
  if(state.id==0){remotes.Remove(actor);return;}
  remotes[actor]=new Remote{state=state,expiry=Now+4.5};
 }
 public static bool RemoteState(Player actor,out DanceState dance){
  dance=default;
  if(!actor||!remotes.TryGetValue(actor,out var entry)||entry.expiry<Now)return false;
  dance=entry.state;
  if(dance.actor==dance.leader)return true;
  return Leader(dance,out dance);
 }
 static bool Leader(DanceState member,out DanceState result){
  result=default;
  if(Playing.actor==member.leader&&Playing.Matches(member)){result=member.WithEpoch(Playing);return true;}
  foreach(var kv in remotes){
   var head=kv.Value.state;
   if(head.actor!=member.leader||!member.Matches(head)||kv.Value.expiry<Now||!kv.Key)continue;
   if(kv.Key.HealthController!=null&&!kv.Key.HealthController.IsAlive)return false;
   result=member.WithEpoch(head);return true;
  }
  return false;
 }
 public static void Start(Emote move,bool menu,DanceState join,float? heading=null){
  displayOnly=false;Preview=menu;
  if(++serial==0)serial++;
  var play=join.id==0?new DanceState{actor=LocalId,leader=LocalId,id=move.id,key=move.signature,run=serial,start=Now+DanceTime.LeadIn}:join.ForActor(LocalId);
  play.facing=heading;Playing=play;
  next=Now+1;
  if(!menu)Publish?.Invoke(Playing);
 }
 // Display-only poses do not advertise playback or animate unrelated preview rigs.
 public static void StartDisplay(Emote move,bool menu,float? heading=null){
  if(Active)Stop();
  Start(move,true,default,heading);
  displayOnly=true;Preview=menu;
 }
 public static void Stop(){
  bool send=Active&&!Preview&&!displayOnly;displayOnly=false;
  Playing=default;Preview=false;
  if(send)Publish?.Invoke(default);
 }
 public static void Step(bool enabled){
  if(!enabled){Stop();remotes.Clear();return;}
  if(remotes.Count>0){
   expired.Clear();
   foreach(var kv in remotes)if(!kv.Key||kv.Value.expiry<Now)expired.Add(kv.Key);
   foreach(var p in expired)remotes.Remove(p);
  }
  if(!Active||Preview||displayOnly)return;
  if(Following){
   if(!Leader(Playing,out var latest)){Stop();return;}
   Playing=latest;
  }else if(Playing.actor<0&&LocalId>=0){
   var s=Playing;s.actor=s.leader=LocalId;Playing=s;next=0;
  }
  if(Now>=next){next=Now+1;Publish?.Invoke(Playing);}
 }
 public static DanceState Read(Player actor,bool preview){
  if(preview||(!Preview&&actor&&actor.IsYourPlayer))return displayOnly?default:Playing;
  return RemoteState(actor,out var state)?state:default;
 }
}
}