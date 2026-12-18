using System;
using System.Collections.Generic;
using System.IO;
using com.volcano.characterbridge;
using UnityEngine;

// Run in an isolated Unity editor. Only motion channels and numeric timestamps are used.
public static class LoopFitCheck {
 static void Check(bool ok,string why){if(!ok)throw new Exception("Loop check: "+why);}
 static void Near(double a,double b){Check(Math.Abs(a-b)<.00001,a+" != "+b);}
 public static void Run(){
  var motion=Environment.GetEnvironmentVariable("CB_LOOP_TEST");
  var tracks=new Dictionary<string,ClipData>();
  ClipData.Decode(File.ReadAllBytes(motion+".motion"),tracks,true);
  ClipData.Decode(File.ReadAllBytes(motion+"_Face.motion"),tracks,true);
  var t=tracks[Path.GetFileName(motion)];
  t.weights=tracks[t.name+"_Face"].weights;
  var p=DancePlan.Create(t.duration,16,0,"auto",t.Seam);
  Debug.Log("CB TEST StoneFly "+p+" costHead="+t.Seam(t.duration-16,t.duration)+" costTail="+t.Seam(0,16));
  Check(p.mode=="head","pose match");Near(p.start,53.0/30);Near(p.lead,p.start);
  Near(p.Motion(0),0);Near(p.Motion(.75),.75);
  Near(p.Motion(p.lead+16*500+3.125),p.start+3.125);
  Near(p.Motion(p.lead+16*500),p.start);
  var atStart=DancePlan.Create(t.duration,16,0,"tail",null);
  var atEnd=DancePlan.Create(t.duration,16,0,"head",null);
  Near(atStart.lead,0);Near(atStart.Motion(0),0);Near(atStart.Motion(15.999),15.999);Near(atStart.Motion(16),0);
  Near(atEnd.lead,53.0/30);Near(atEnd.Motion(atEnd.lead+15.999),t.duration-.001);
  Near(atEnd.Motion(atEnd.lead+16),atEnd.start);
  Near(new DanceCue(0,atEnd.lead,false).loopDelay,53.0/30);
  Debug.Log("CB ANCHOR PASS start="+atStart+" end="+atEnd);
  var q=DancePlan.Create(t.duration,16,1.8,"auto",t.Seam);
  Near(q.Motion(.9),q.start*.5);Near(q.Motion(1.8),q.start);
  Near(q.Motion(1.8+16*200+9.25),q.start+9.25);
  var pre=new DanceCue(-.12,q.lead,true);
  Check(pre.playIntro,"intro scheduled");Near(pre.delay,.12);Near(pre.loopDelay,1.92);Near(pre.introOffset,0);
  var middle=new DanceCue(.73,q.lead,true);
  Check(middle.playIntro,"mid intro");Near(middle.introOffset,.77);Near(middle.loopDelay,1.07);
  var edge=new DanceCue(1.79,q.lead,true);
  Check(!edge.playIntro,"skip expired intro");Near(edge.loopOffset,.03);
  var late=new DanceCue(1.8+16*200+9.25,q.lead,true);
  Check(!late.playIntro,"late join");
  Check(Math.Abs(DanceTime.Sample(late.loopOffset,48000,16*48000)-445920)<=1,"sample offset");
  var silent=new DanceCue(0,p.lead,false);
  Check(!silent.playIntro,"no intro");Near(silent.loopDelay,p.start);
  Near(DancePlan.Create(4,8,0,"auto",null).Motion(5.5),1.5);
  Near(DancePlan.Create(4,4,1,"auto",null).Motion(0),3);
  Near(DancePlan.Create(4,4,1,"auto",null).Motion(1),0);
  Near(DancePlan.Create(4,4.02,0,"strict",null).period,4.02);
  Near(DancePlan.Create(17,16,0,"tail",null).Motion(16),0);
  Near(DancePlan.Create(17,16,0,"scale",null).Motion(8),8.5);
  Near(DancePlan.Create(17,16,0,"auto",(a,b)=>a).lead,0);
  bool rejected=false;
  try{DancePlan.Create(17,16,0,"strict",null);}catch(ArgumentException){rejected=true;}
  Check(rejected,"strict timing");
  Debug.Log("CB LOOP TEST PASS intro + late join + 500 loops + strict + scale + head/tail + silent prefix");
 }
}