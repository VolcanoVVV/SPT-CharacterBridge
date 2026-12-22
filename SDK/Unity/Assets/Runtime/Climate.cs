using System;

namespace CharacterBridge {
// Pure functions shared by the runtime, author preview and regression runner.
// Distances in metres, temperature in Celsius. Fog is a weather signal,
// not a measured extinction coefficient.
internal struct Climate {
 internal bool Weather,Season,Cold,DaylightKnown;
 internal float Fog,Rain,Snow,Terrain,Temperature,WindX,WindZ,Day;
 internal int Epoch;
 internal static float Bound(float x,float lo,float hi,float fallback=0)=>
  float.IsNaN(x)||float.IsInfinity(x)?fallback:Math.Max(lo,Math.Min(x,hi));
 internal static float Unit(float x)=>Bound(x,0,1);
 internal static Climate Sample(bool weather,bool season,bool winter,float precipitation,float fog,float terrain,
   float temperature,float windX,float windZ,float daylight,int epoch){
  float amount=weather?Unit(precipitation):0;
  return new Climate{Weather=weather,Season=season,Cold=winter,Epoch=epoch,
   Rain=winter?0:amount,Snow=winter?amount:0,Terrain=season?Unit(terrain):0,
   Fog=weather?Unit(fog):0,Temperature=weather?Bound(temperature,-80,70,10):10,
   WindX=weather?Bound(windX,-150,150):0,WindZ=weather?Bound(windZ,-150,150):0,
   DaylightKnown=daylight>=0&&daylight<=1,Day=Bound(daylight,0,1)};
 }
 internal static float DistanceMix(float meters,float start,float end){
  float t=Unit((meters-start)/Math.Max(1,end-start));
  return t*t*(3-2*t);
 }
 internal static float FogMix(float fog,float meters,float enclosure,float gain){
  // SPT 4.1.6 presets supply densities around .0013 to .012.
  float depth=Math.Min(.05f,Unit(fog))*Math.Max(0,meters-2)*.85f;
  return Math.Min(.82f,Unit((1-(float)Math.Exp(-depth))*(1-.92f*Unit(enclosure))*Bound(gain,0,2)));
 }
 internal static float Advance(float cover,Climate sample,float roof,float seconds){
  if(!sample.Weather)return Unit(cover);
  // Exact solution of dC/dt = snowfall*(1-C) - melt*C.
  float outside=1-Unit(roof);
  float snow=sample.Snow*outside*.048f;
  float melt=.0012f+.012f*(1-outside)+.004f*Bound(sample.Temperature,0,25)+.12f*sample.Rain*outside;
  float rate=snow+melt;
  return Unit(cover+(snow/rate-cover)*(1-(float)Math.Exp(-rate*Bound(seconds,0,120))));
 }
}
internal struct SnowHistory {
 bool ready;
 int epoch,frame;
 float last,amount;
 internal float Step(Climate sample,float roof,float now,int tick){
  if(!ready||epoch!=sample.Epoch||now<last){
   ready=true;epoch=sample.Epoch;last=now;frame=tick;amount=0;
  }else if(frame!=tick){
   // Do not infer snowfall during a long interval outside the camera.
   float seconds=now-last;
   if(seconds>2)sample.Snow=0;
   amount=Climate.Advance(amount,sample,roof,seconds);
   last=now;frame=tick;
  }
  return amount;
 }
}
}
