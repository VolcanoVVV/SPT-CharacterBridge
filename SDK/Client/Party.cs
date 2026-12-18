using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EFT;
using UnityEngine;
using UnityEngine.EventSystems;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 ConfigEntry<float> volume,fullDistance,silentDistance,joinDistance;
 ConfigEntry<KeyboardShortcut> joinKey;
 Player nearby;
 Emote offered;
 DanceState invitation;
 float nearest;
 GUIStyle prompt;
 Font promptFont;
 string hint;
 int hintMeters;
 double nextHint;
 KeyCode consumed;
 bool waitingRelease;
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
  fullDistance=General("动作音频","开始衰减距离 (米)",7f,new ConfigDescription("到最近一名同组舞者的距离。",new AcceptableValueRange<float>(0,99)));
  silentDistance=General("动作音频","静音距离 (米)",20f,new ConfigDescription("线性衰减到静音。至少比起点远 0.1 米。",new AcceptableValueRange<float>(1,100)));
  joinDistance=General("联机跟跳","邀请距离 (米)",7f,new ConfigDescription("站在舞者附近时显示跟跳提示。",new AcceptableValueRange<float>(1,30)));
  joinKey=General("联机跟跳","跟跳按键",new KeyboardShortcut(KeyCode.F),"仅在出现提示时生效，避免与动作转盘使用同一按键。");
 }
 static Emote Match(Pack p,int id,uint key=0){
  if(p==null||id<1||id>=p.byId.Length)return null;
  var move=p.byId[id];
  return move!=null&&(key==0||move.signature==key)?move:null;
 }
 Pack wearing;
 Player checkedPlayer;
 double recheck;
 Pack WornPack(Player me){
  foreach(var pair in layers)if(!pair.Key.Preview&&pair.Value.actor==me)return pair.Value.pack;
  if(checkedPlayer==me&&ActionBus.Now<recheck)return wearing;
  recheck=ActionBus.Now+.5;checkedPlayer=me;wearing=null;
  if(!me.PlayerBody)return null;
  var parts=me.PlayerBody.GetComponentsInChildren<SkinnedMeshRenderer>(true);
  foreach(var p in packs){
   bool matches=true;
   foreach(string name in p.p.selectors){
    bool found=false;
    foreach(var r in parts)if(r&&r.sharedMesh&&r.sharedMesh.name==name){found=true;break;}
    if(!found){matches=false;break;}
   }
   if(matches)return wearing=p;
  }
  return null;
 }
 static bool TextEntry(){
  var obj=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
  return obj&&(obj.GetComponent("TMP_InputField")||obj.GetComponent("InputField"));
 }
 bool JoinPressed(){
  if(!nearby||offered==null||observing||pressing||!inputReady||ActionBus.LocalId<0||!Input.GetKeyDown(joinKey.Value.MainKey)||!joinKey.Value.IsDown()||TextEntry())return false;
  var player=Local;
  if(!Alive(player)||!Alive(nearby)||Busy(player)||Vector3.Distance(player.Position,nearby.Position)>joinDistance.Value||
     !ActionBus.RemoteState(nearby,out var state)||!invitation.Matches(state)||!state.Compatible(offered))return false;
  ChooseAction(offered.id,state,offered);
  if(!observing||!ActionBus.Following)return false;
  blockFrame=Time.frameCount;waitingRelease=true;consumed=joinKey.Value.MainKey;
  Logger.LogInfo("Joined dance "+state.id+" at "+(ActionBus.Now-state.start).ToString("F3")+" s");
  return true;
 }
 void Hint(){
  if(!nearby||offered==null||observing||pressing||!enabledSetting.Value||!Application.isFocused||Event.current.type!=EventType.Repaint)return;
  if(prompt==null){
   promptFont=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","Arial"},26);
   prompt=new GUIStyle(GUI.skin.label){font=promptFont,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,richText=false,wordWrap=false};
   prompt.normal.textColor=new Color(.77f,.96f,1);
  }
  if(ActionBus.Now>=nextHint||hintMeters!=Mathf.RoundToInt(nearest*10)){
   hintMeters=Mathf.RoundToInt(nearest*10);nextHint=ActionBus.Now+.25;
   hint="[ "+joinKey.Value+" ]   跟跳   "+offered.name+"    "+nearest.ToString("F1")+" m";
  }
  var matrix=GUI.matrix;var color=GUI.color;var depth=GUI.depth;
  try{
   GUI.matrix=Matrix4x4.identity;GUI.depth=-26900;
   float k=Mathf.Clamp(Screen.height/1080f,.75f,2);
   prompt.fontSize=(int)(19*k);
   var rect=new Rect(Screen.width*.5f-175*k,Screen.height*.686f,350*k,44*k);
   GUI.color=new Color(.01f,.05f,.12f,.87f);GUI.DrawTexture(rect,Texture2D.whiteTexture);
   GUI.color=new Color(.24f,.88f,1);GUI.DrawTexture(new Rect(rect.x,rect.y,4*k,rect.height),Texture2D.whiteTexture);
   GUI.color=Color.white;GUI.Label(rect,hint,prompt);
  }finally{GUI.matrix=matrix;GUI.color=color;GUI.depth=depth;}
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
  var last=offered;
  nearby=null;offered=null;nearest=joinDistance.Value;
  if(!ActionBus.Active&&!ActionBus.HasPeers&&voices.Count==0){checkedPlayer=null;wearing=null;return;}
  var me=Local;
  if(ActionBus.Active&&activeMove!=null)Sound(ActionBus.Playing,activeMove,0);
  if(ActionBus.HasPeers&&Alive(me)){
   bool canJoin=!pressing&&!observing&&!Busy(me)&&Application.isFocused&&!TextEntry()&&ActionBus.LocalId>=0&&joinKey.Value.MainKey!=KeyCode.None&&joinKey.Value.MainKey!=danceKey.Value.MainKey;
   var local=canJoin?WornPack(me):null;
   foreach(var pair in layers){
    var layer=pair.Value;var who=layer.actor;
    if(pair.Key.Preview||!who||who.IsYourPlayer||!ActionBus.RemoteState(who,out var s)||!Alive(who))continue;
    var remote=Match(layer.pack,s.id,s.key);if(remote==null)continue;
    float distance=Vector3.Distance(me.Position,who.Position);
    Sound(s,remote,distance);
    if(local==null||distance>nearest)continue;
    var move=Match(local,s.id,s.key);if(move==null)continue;
    nearest=distance;nearby=who;offered=move;invitation=s;
   }
  }
  if(last!=offered)nextHint=0;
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
  voices.Clear();wearing=null;checkedPlayer=null;nearby=null;offered=null;waitingRelease=false;activeMove=null;
  if(promptFont)UnityEngine.Object.Destroy(promptFont);
  promptFont=null;prompt=null;
 }
}
}
