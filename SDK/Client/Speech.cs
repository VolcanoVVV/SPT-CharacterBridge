using System;
using BepInEx.Configuration;
using Dissonance;
using HarmonyLib;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class Plugin {
 ConfigEntry<bool> phrases,voipMouth;
 ConfigEntry<float> lipStrength,lipGain;
 ConfigEntry<KeyboardShortcut> localTalk;
 void SetupSpeech(){
  const string group="语音口型";
  phrases=General(group,"角色台词",true,"只分析当前说话角色的语音声源。不会跟随背景音乐或武器声。");
  voipMouth=General(group,"游戏语音",true,"本机只在游戏 VOIP 发话且未静音时使用游戏已有的音频，其他玩家使用各自的语音播放源。");
  localTalk=General(group,"离线口型按键",new KeyboardShortcut(KeyCode.None),"可选，默认未绑定。战局内按住才打开默认麦克风，仅驱动本地口型，不向游戏发送语音。松开或失焦即停止。");
  lipStrength=General(group,"口型幅度",.8f,new ConfigDescription("0 关闭全部口型输入。保留角色表情和动作权重。",new AcceptableValueRange<float>(0,1)));
  lipGain=General(group,"声音灵敏度",1f,new ConfigDescription("只影响口型识别，背景音引起误动时调低。",new AcceptableValueRange<float>(.25f,4)));
 }
 // Do not use Player.SpeechSource. Its getter obtains a voice from the pool
 // even when idle. Read the current owner each sample so recycled voices stop.
 static readonly System.Reflection.FieldInfo speechField=AccessTools.Field(typeof(EFT.Player),"_speechSource");


 sealed class Talking {
  public readonly SpeechPose pose;
  public Rig extensionRig;
  readonly SpeechSpectrum spectrum=new SpeechSpectrum();
  readonly float[] buffer=new float[AudioSettings.outputSampleRate>48000?2048:1024];
  float[] multichannel;
  DissonanceComms comms;
  VoiceFeed feed;
  AudioClip capture;
  bool attempted,failed,running,micFault;
  int lastPosition;
  float lastAdvance;
  public Talking(SkinnedMeshRenderer skin,PmxPerformance data){
   pose=new SpeechPose(skin,new FacePose(skin.sharedMesh,data));
  }
  void Subscribe(DissonanceComms next){
   if(ReferenceEquals(next,comms))return;
   var old=comms;var sub=feed;
   comms=null;feed=null;
   sub?.Close();
   if(old&&sub!=null)old.UnsubscribeFromRecordedAudio(sub);
   if(!next)return;
   comms=next;feed=new VoiceFeed();
   comms.SubscribeToRecordedAudio(feed);
  }
  void ReleaseMic(){
   attempted=false;
   if(!capture)return;
   var old=capture;capture=null;
   multichannel=null;
   try{Microphone.End(null);}finally{UnityEngine.Object.Destroy(old);}
  }
  void Offline(bool held){
   if(!held){if(attempted)ReleaseMic();return;}
   if(attempted)return;
   attempted=true;
   if(Microphone.devices.Length==0||Microphone.IsRecording(null))return;
   capture=Microphone.Start(null,true,1,24000);
   if(capture&&capture.channels>1)multichannel=new float[buffer.Length*capture.channels];
   lastPosition=0;lastAdvance=Time.realtimeSinceStartup;
  }
  SpeechSpectrum.Vowels MicrophoneFrame(float gain){
   int pos=Microphone.GetPosition(null);
   if(pos!=lastPosition){lastPosition=pos;lastAdvance=Time.realtimeSinceStartup;}
   if(pos<=0||Time.realtimeSinceStartup-lastAdvance>=.1f)return default;
   if(!capture.GetData(multichannel??buffer,(pos+capture.samples-buffer.Length)%capture.samples))return default;
   if(multichannel!=null){
    int channels=capture.channels;
    for(int i=0;i<buffer.Length;i++)buffer[i]=multichannel[i*channels];
   }
   return spectrum.Analyze(buffer,buffer.Length,capture.frequency,gain);
  }
  public void Stop(){
   if(!running)return;
   running=false;
   pose.Reset();
   spectrum.Clear();
   Array.Clear(buffer,0,buffer.Length);
   try{ReleaseMic();}finally{Subscribe(null);}
  }
  SpeechSpectrum.Vowels Source(AudioSource src,float gain){
   if(!src||!src.isActiveAndEnabled||!src.isPlaying||src.mute||src.volume<=0)return default;
   src.GetOutputData(buffer,0);
   return spectrum.Analyze(buffer,buffer.Length,AudioSettings.outputSampleRate,gain);
  }
  public void Step(Plugin plugin,EFT.Player player,float dt){
   if(failed||!pose.Available)return;
   try{
    if(!player||plugin.lipStrength.Value<=0||dt<=0||!Alive(player)){
     Stop();return;
    }
    running=true;
    float gain=plugin.lipGain.Value;
    bool local=player.IsYourPlayer;
    var key=plugin.localTalk.Value;
    bool held=local&&Application.isFocused&&key.MainKey!=KeyCode.None&&!plugin.PanelBlocks&&!TextEntry()&&key.IsPressed();
    var active=local&&plugin.voipMouth.Value&&Application.isFocused&&player.VoipController?.Status.Value==EFT.EVoipControllerStatus.Talking
     ?player.DissonanceComms:null;
    if(!active||!active.isActiveAndEnabled||!active.IsNetworkInitialized||active.IsMuted)active=null;
    SpeechSpectrum.Vowels best=default;
    if(local&&!micFault){
     try{
      bool wasListening=feed!=null||capture;
      Offline(held&&!active);
      Subscribe(active);
      if(feed!=null){
       int n=feed.Read(buffer,out int hz);
       if(n>0)best=spectrum.Analyze(buffer,n,hz,gain);
      }else if(capture)best=MicrophoneFrame(gain);
      else if(wasListening){spectrum.Clear();Array.Clear(buffer,0,buffer.Length);}
     }catch(Exception error){
      // Device or comms failures must not interrupt actor speech and posing.
      micFault=true;plugin.Note(error);plugin.StopTalking(this);
     }
    }else if(!local&&plugin.voipMouth.Value)best=Source(player.VoipAudioSource,gain);
    if(plugin.phrases.Value&&speechField?.GetValue(player) is BetterSource speech&&speech){
     var phrase=Source(speech.source1,gain);
     if(phrase.Sum>best.Sum)best=phrase;
    }
    if(extensionRig!=null){
     var frame=new API.Vowels{A=best.a,I=best.i,U=best.u,E=best.e,O=best.o};
     if(API.Foundation.Voice(extensionRig.ExtensionActor,ref frame))best=new SpeechSpectrum.Vowels{a=frame.A,i=frame.I,u=frame.U,e=frame.E,o=frame.O};
    }
    pose.Apply(best,dt,plugin.lipStrength.Value);
   }catch(Exception error){
    failed=true;
    try{Stop();}catch(Exception stop){plugin.Note(stop);}
    plugin.Note(error);
   }
  }
 }
 void StopSpeech(Layer layer)=>StopTalking(layer?.talk);
 void StopTalking(Talking talk){
  try{talk?.Stop();}catch(Exception error){Note(error);}
 }
}
}
