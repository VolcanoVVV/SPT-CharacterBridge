using System;
using UnityEngine;
namespace CharacterBridge {
// One transport per dance group, based on the same epoch as the bone sampler.
public static class DanceTime {
 public const double LeadIn=.12;
 public static float Gain(float meters,float near,float far,float volume){
  near=Mathf.Max(0,near);far=Mathf.Max(near+.1f,far);
  return Mathf.Clamp01(volume)*Mathf.Clamp01(1-(meters-near)/(far-near));
 }
 public static double Period(double seconds,int samples,int hz){
  if(seconds<=0||samples<=0||hz<=0)throw new ArgumentException("Invalid loop duration");
  double length=(double)samples/hz;
  int count=(int)Math.Round(length/seconds);
  if(count<1||Math.Abs(length-count*seconds)>.025)throw new ArgumentException("Audio loop must cover one or more whole animation cycles (25 ms tolerance)");
  return length/count;
 }
 public static int Sample(double seconds,int rate,int count){
  return (int)(Math.Floor(Math.Max(0,seconds)*rate)%count);
 }
 public static int Drift(int expected,int actual,int count){
  int diff=Math.Abs(expected-actual);
  return Math.Min(diff,count-diff);
 }
}
// Gate the local mix only. The shared action clock and sample cursor keep running.
public sealed class VoiceGate {
 public const float Attack=.18f,Release=.24f;
 float phase;
 public float Advance(bool playing,float seconds){
  phase=Mathf.MoveTowards(phase,playing?1:0,Mathf.Max(0,seconds)/(playing?Attack:Release));
  return Mathf.SmoothStep(0,1,phase);
 }
 public void Reset(){phase=0;}
}
// All times are relative to DanceState.start, including late joins. Source seconds
// describe the unmodified motion. Audio is always played at its native rate.
public sealed class DancePlan : IClipTiming {
 double IClipTiming.lead=>lead;
 public readonly double lead,start,span,period;
 public readonly int cycles;
 public readonly string mode;
 DancePlan(double lead,double start,double span,double period,int cycles,string mode){
  this.lead=lead;this.start=start;this.span=span;this.period=period;this.cycles=cycles;this.mode=mode;
 }
 public static DancePlan Create(double body,double loop,double intro,string fit,Func<double,double,double> seam){
  if(!(body>0&&body<=120&&loop>0&&loop<=86400&&intro>=0&&intro<=86400))
   throw new ArgumentException("Invalid dance duration");
  int count=Math.Max(1,(int)Math.Round(loop/body));
  bool aligned=Math.Abs(loop-body*count)<=.025;
  if(string.IsNullOrEmpty(fit))fit="strict";
  if(fit=="strict"&&!aligned)throw new ArgumentException("Audio loop must cover one or more whole animation cycles (25 ms tolerance)");
  if(fit!="strict"&&fit!="auto"&&fit!="head"&&fit!="tail"&&fit!="scale")throw new ArgumentException("Unknown loop fit");
  double period=loop/count;
  if(aligned||fit=="scale"||fit=="strict"||period>=body||(fit=="auto"&&loop>body))
   return new DancePlan(intro,0,body,period,count,aligned?"aligned":"scale");
  double excess=body-period;
  if(fit=="auto"){
   if(intro>0&&Math.Abs(intro-excess)<=.025)fit="head";
   else if(period<body*.65)return new DancePlan(intro,0,body,period,count,"scale");
   else{
    // Compare both boundary poses once, never in the per-frame sampler.
    double head=seam(excess,body),tail=seam(0,period);
    fit=head+1e-7<tail?"head":"tail";
   }
  }
  double start=fit=="head"?excess:0;
  return new DancePlan(intro>0?intro:start,start,period,period,count,fit);
 }
 public double Motion(double elapsed){
  elapsed=Math.Max(0,elapsed);
  if(elapsed<lead&&start>0)return start*elapsed/lead;
  // An intro audio clip without a motion prefix pre-rolls the cyclic motion.
  double phase=(elapsed-lead)%period;
  if(phase<0)phase+=period;
  return start+span*(phase/period);
 }
 public override string ToString()=>FormattableString.Invariant($"{mode} intro={lead:F6}s motion=[{start:F6},{start+span:F6}] period={period:F6}s cycles={cycles}");
}
// Relative DSP times and sample offsets, with no dependence on render frame rate.
public readonly struct DanceCue {
 public readonly double delay,loopDelay,loopOffset,introOffset;
 public readonly bool playIntro;
 public DanceCue(double elapsed,double lead,bool intro){
  delay=Math.Max(.04,-elapsed);
  introOffset=Math.Max(0,elapsed+delay);
  playIntro=intro&&introOffset<lead;
  loopDelay=Math.Max(delay,lead-elapsed);
  loopOffset=Math.Max(0,introOffset-lead);
 }
}
public sealed class LoopVoice:IDisposable {
 readonly VoiceGate gate=new VoiceGate();
 readonly AudioSource source;
 AudioSource first;
 float level;
 double lastDsp,scheduled,nextCheck,loopAt;
 public float Volume=>source?source.volume:0;
 public bool pendingOrPlaying=>source&&source.clip&&(source.isPlaying||AudioSettings.dspTime<loopAt);
 public int Starts {get;private set;}
 public int SamplePosition=>source?source.timeSamples:0;
 public LoopVoice(bool muted=false){
  var go=new GameObject("CharacterBridge.GroupAudio"){hideFlags=HideFlags.HideAndDontSave};
  source=Create(go,muted,true);
 }
 static AudioSource Create(GameObject go,bool muted,bool loop){
  var s=go.AddComponent<AudioSource>();
  s.playOnAwake=false;s.mute=muted;s.loop=loop;s.spatialBlend=0;
  s.dopplerLevel=0;s.volume=0;s.priority=150;
  return s;
 }
 static bool Ready(AudioClip clip){
  if(clip.loadState==AudioDataLoadState.Unloaded)clip.LoadAudioData();
  return clip.loadState==AudioDataLoadState.Loaded;
 }
 void Gain(float value){
  source.volume=value;
  if(first)first.volume=value;
 }
 public bool Release(float delta){
  if(!source||!source.clip||AudioSettings.dspTime<scheduled)return true;
  Gain(level*gate.Advance(false,delta));lastDsp=AudioSettings.dspTime;
  return source.volume<=0;
 }
 public void Sync(AudioClip audio,double elapsed,float gain,AudioClip intro=null,double lead=0){
  if(!source||!audio||gain<=0){Stop();return;}
  var cue=new DanceCue(elapsed,lead,intro);
  bool needIntro=cue.playIntro;
  // Preload both segments before scheduling. A late join skips the expired segment.
  bool ready=Ready(audio);
  if(needIntro)ready&=Ready(intro);
  if(!ready)return;
  double dsp=AudioSettings.dspTime;
  level=Mathf.Clamp01(gain);
  bool continuing=source.clip==audio;
  if(continuing){
   float elapsedDsp=(float)Math.Max(0,dsp-Math.Max(lastDsp,scheduled));
   lastDsp=dsp;
   Gain(level*gate.Advance(true,elapsedDsp));
   if(dsp<nextCheck)return;
   nextCheck=dsp+.45;
   if(elapsed<lead){
    if(Math.Abs((loopAt-dsp)-(lead-elapsed))<.075)return;
   }else if(source.isPlaying&&dsp>=loopAt){
    int delta=DanceTime.Drift(DanceTime.Sample(elapsed-lead,audio.frequency,audio.samples),source.timeSamples,audio.samples);
    if(delta<audio.frequency*.075)return;
   }
  }
  if(!continuing){gate.Reset();Gain(0);}
  source.Stop();source.clip=audio;lastDsp=dsp;
  if(first){first.Stop();first.clip=null;}
  // Both sources share a single DSP boundary. Never wait for Update to start the loop.
  loopAt=dsp+cue.loopDelay;
  scheduled=needIntro?dsp+cue.delay:loopAt;
  if(needIntro){
   if(!first)first=Create(source.gameObject,source.mute,false);
   first.clip=intro;first.volume=source.volume;
   first.timeSamples=DanceTime.Sample(cue.introOffset,intro.frequency,intro.samples);
   first.PlayScheduled(scheduled);first.SetScheduledEndTime(loopAt);
  }
  source.timeSamples=DanceTime.Sample(cue.loopOffset,audio.frequency,audio.samples);
  source.PlayScheduled(loopAt);
  nextCheck=scheduled+.45;Starts++;
 }
 public void Stop(){
  if(source&&source.clip){source.Stop();source.clip=null;}
  if(first){first.Stop();first.clip=null;}
  scheduled=nextCheck=lastDsp=loopAt=0;gate.Reset();
 }
 public void Dispose(){if(source){Stop();UnityEngine.Object.Destroy(source.gameObject);}}
}
}
