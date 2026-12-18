using System;
using UnityEngine;
using com.volcano.characterbridge;
public sealed class DanceAudioCheck {
 AudioClip sound;
 LoopVoice loop;
 double epoch;
 int steps;
 bool done;
 public void Begin(Emote[] actions){
  void Assert(bool value,string name){if(!value)throw new Exception(name);}
  Assert(DanceTime.Gain(6,7,20,1)==1&&DanceTime.Gain(7,7,20,1)==1&&
         Mathf.Abs(DanceTime.Gain(13.5f,7,20,.7f)-.35f)<.0001f&&DanceTime.Gain(20,7,20,1)==0&&
         DanceTime.Gain(21,7,20,1)==0,"falloff");
  Assert(DanceTime.Sample(7.5,48000,307200)==52800&&DanceTime.Drift(2,307198,307200)==4,"phase wrap");
  bool rejected=false;
  try{DanceTime.Period(3.2,240000,48000);}catch(ArgumentException){rejected=true;}
  Assert(rejected,"loop mismatch");
  var gate=new VoiceGate();
  Assert(gate.Advance(true,0)==0&&Math.Abs(gate.Advance(true,.09f)-.5f)<.001f&&gate.Advance(true,.1f)==1,"attack");
  Assert(Math.Abs(gate.Advance(false,.12f)-.5f)<.001f&&gate.Advance(true,.02f)>.5f&&gate.Advance(false,.25f)==0,"release and resume");
  Debug.Log("PF AUDIO PASS 180 ms attack, 240 ms release, smooth resume");
  Debug.Log("PF AUDIO PASS 7m=100%, 13.5m=50%, 20m=0%, seek/wrap and bad length");
  if(Environment.GetEnvironmentVariable("CB_SILENT_TEST")!="1"){Debug.Log("PF SOUND RELEASE tracks="+Array.FindAll(actions,a=>a.sound!=null).Length);done=true;return;}
  sound=actions[0].sound;
  Assert(sound&&!actions[1].sound&&Math.Abs(actions[0].data.period-3.2)<.002,"sound metadata");
  Debug.Log("PF SOUND BUNDLE PASS samples="+sound.samples+" rate="+sound.frequency+" seconds="+sound.length);
  loop=new LoopVoice(true);sound.LoadAudioData();
 }
 public bool Tick(){
  if(done)return true;
  if(steps++>1200)throw new Exception("Audio probe timeout "+sound.loadState);
  if(sound.loadState!=AudioDataLoadState.Loaded)return false;
  if(loop.Starts==0){epoch=AudioSettings.dspTime;loop.Sync(sound,7.5,1);return false;}
  double dt=AudioSettings.dspTime-epoch;
  if(dt<.18)return false;
  if(!loop.pendingOrPlaying)throw new Exception("Audio transport not playing");
  int wanted=DanceTime.Sample(dt+7.5,sound.frequency,sound.samples);
  float error=1000f*DanceTime.Drift(wanted,loop.SamplePosition,sound.samples)/sound.frequency;
  Debug.Log("PF DSP SEEK offset=7.50s errorMs="+error+" starts="+loop.Starts);
  if(error>100)throw new Exception("Late join seek");
  loop.Sync(sound,7.5+dt,.5f);
  if(loop.Starts!=1)throw new Exception("Unnecessary restart");
  if(loop.Volume<=0||loop.Volume>.501f)throw new Exception("attack gain");
  float before=loop.Volume;
  if(loop.Release(.12f)||loop.Volume<=0||loop.Volume>=before)throw new Exception("half release");
  loop.Sync(sound,7.5+dt,.5f);
  if(loop.Starts!=1||!loop.Release(.25f)||loop.Volume!=0)throw new Exception("release or resume");
  Debug.Log("PF DSP PASS fade volume, resume without restart, end at zero");
  loop.Stop();if(loop.pendingOrPlaying)throw new Exception("Stop failed");
  loop.Dispose();loop=null;done=true;
  Debug.Log("PF DSP PASS stopped");return true;
 }
}