using System;
using System.IO;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 // Keep the previous raid after BepInEx has reset LogOutput.log.
 bool logUnavailable;
 void PortraitLog(string message){
  if(logUnavailable)return;
  try{
   var path=Path.Combine(Path.GetDirectoryName(BepInEx.Paths.ConfigPath),"CharacterBridge-Portrait.log");
   var file=new FileInfo(path);
   if(file.Exists&&file.Length>131072){
    File.Copy(path,path+".prev",true);
    File.WriteAllText(path,"");
   }
   File.AppendAllText(path,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+message+Environment.NewLine);
  }catch(Exception e){logUnavailable=true;Logger.LogWarning("Portrait log unavailable: "+e.Message);}
 }
 Camera raidCamera;
 int waitingFrame=-1,missed;
 bool nativeFallback;
 float reportAt;
 string lastReport;
 int resolvedWidth,resolvedHeight;
 string route;
 void EnterCamera(Camera cam){
  if(ReferenceEquals(raidCamera,cam))return;
  raidCamera=cam;waitingFrame=-1;missed=0;nativeFallback=false;
  resolvedWidth=resolvedHeight=0;
  route=null;lastReport=null;reportAt=0;
  PortraitLog($"camera={cam.name} id={cam.GetInstanceID()} path={cam.actualRenderingPath} rect={cam.rect} hook={scaledHook}");
 }
 void WatchOutput(Camera cam,bool enabled){
  if(cam.rect!=new Rect(0,0,1,1))nativeFallback=false;
  if(!enabled){
   nativeFallback=false;waitingFrame=-1;missed=0;route=null;return;
  }
  if(waitingFrame<0||waitingFrame==Time.frameCount)return;
  waitingFrame=-1;
  if(++missed==2){
   nativeFallback=cam.rect==new Rect(0,0,1,1);
   route="missing image callback";
   PortraitLog("missing two SSAA callbacks, native fallback="+nativeFallback);
  }
 }
 void OutputSeen(Camera cam,RenderTexture dst,bool propagated,int applied){
  if(cam!=raidCamera)return;
  waitingFrame=-1;missed=0;nativeFallback=false;
  route=!dst?"no output":applied==0?"no matching capture":propagated?"propagator":"source";
  resolvedWidth=dst?dst.width:0;resolvedHeight=dst?dst.height:0;
 }
 void ReportFrame(Camera cam,int w,int h){
  if(Time.unscaledTime<reportAt)return;
  reportAt=Time.unscaledTime+1;
  int warm=0;
  foreach(var r in rigs)if(!r.Showing)warm++;
  string report=$"input={(w>0?w:cam.scaledPixelWidth)}x{(h>0?h:cam.scaledPixelHeight)} output="+
   (w>0?$"{route??"pending"} {resolvedWidth}x{resolvedHeight}":"native")+
   $" packs={packs.Count} rigs={rigs.Count} standby={warm} strength={selfShadow.Value:F4} softness={shadowSoftness.Value:F4}";
  if(UsePortrait2)report+=$" Portrait2={portraitBatch.Active}->{portraitBatch.Groups}";
  foreach(var pack in packs){
   var fx=pack.fx;
   report+=" "+pack.p.id+" ";
   if(fx==null||fx.Targets==0){report+="no tracked meshes";continue;}
   report+=$"{fx.Status} tracked={fx.Targets} full={fx.LastDraws-fx.LastHosts} host={fx.LastHosts} maps={fx.LastMaps} depthPass={fx.CanShadow} repairs={fx.Repairs}";
  }
  if(lastReport==report)return;
  lastReport=report;PortraitLog(report);
 }
}
}