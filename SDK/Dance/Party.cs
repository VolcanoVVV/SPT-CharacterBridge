using Pack=CharacterBridge.WorkshopRuntime.CharacterModel;
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EFT;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class DancePlugin {
 ConfigEntry<float> volume,fullDistance,silentDistance;
 sealed class Mix {
  public LoopVoice voice;
  public double elapsed;
  public float gain;
  public AudioClip sound,intro;
  public double lead;
  public int seen;
 }
 readonly Dictionary<ulong,Mix> voices=new Dictionary<ulong,Mix>();
 readonly List<ulong> staleVoices=new List<ulong>();
 void SetupParty(){
  volume=General("动作音频","音量 (%)",70f,new ConfigDescription("所有舞蹈音轨的音量。设为 0 静音。",new AcceptableValueRange<float>(0,100)));
  fullDistance=General("动作音频","开始衰减距离 (米)",7f,new ConfigDescription("同组音轨在此距离内保持原音量。本机播放距离为零。",new AcceptableValueRange<float>(0,99)));
  silentDistance=General("动作音频","静音距离 (米)",20f,new ConfigDescription("线性衰减到静音。至少比起点远 0.1 米。",new AcceptableValueRange<float>(1,100)));
 }
 Emote Match(Pack p,int id,uint key=0){
  if(p==null||id<1)return null;
  var moves=Catalog(p).byId;
  if(id>=moves.Length)return null;
  var move=moves[id];
  return move!=null&&(key==0||move.signature==key)?move:null;
 }
 void Sound(DanceState s,Emote move,float meters){
  if(move==null||!move.sound||volume.Value<=0)return;
  float gain=DanceTime.Gain(meters,fullDistance.Value,silentDistance.Value,volume.Value*.01f);
  if(gain<=0)return;
  if(!voices.TryGetValue(s.Group,out var mix)){
   mix=new Mix{voice=new LoopVoice()};voices.Add(s.Group,mix);
  }
  if(mix.seen!=Time.frameCount||gain>mix.gain){
   mix.seen=Time.frameCount;mix.gain=gain;mix.sound=move.sound;mix.intro=move.introSound;mix.lead=move.data.plan?.lead??0;mix.elapsed=ActionBus.Now-s.start;
  }
 }
 void PartyTick(){
  if(!ActionBus.Active&&!ActionBus.HasPeers&&voices.Count==0)return;
  if(ActionBus.Active&&activeMove!=null)Sound(ActionBus.Playing,activeMove,0);
  if(ActionBus.HasPeers&&Alive(Local)){
   foreach(var pair in core.targets){
    var who=pair.actor;
    if(pair.rig.Preview||!who||who.IsYourPlayer||!ActionBus.RemoteState(who,out var s)||!Alive(who))continue;
    Sound(s,Match(pair.source,s.id,s.key),Vector3.Distance(Local.Position,who.Position));
   }
  }
  staleVoices.Clear();
  foreach(var pair in voices){
   var mix=pair.Value;
   if(mix.seen!=Time.frameCount){
    if(volume.Value>0&&!mix.voice.Release(Time.unscaledDeltaTime))continue;
    mix.voice.Dispose();staleVoices.Add(pair.Key);
   }
   else mix.voice.Sync(mix.sound,mix.elapsed,mix.gain,mix.intro,mix.lead);
  }
  foreach(var key in staleVoices)voices.Remove(key);
 }
 void ClearParty(){
  foreach(var mix in voices.Values)mix.voice.Dispose();
  voices.Clear();activeMove=null;
 }
}
}
