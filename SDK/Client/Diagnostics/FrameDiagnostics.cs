using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using BepInEx.Configuration;
using UnityEngine;
using CharacterBridge.Diagnostics;
using Clock=System.Diagnostics.Stopwatch;

using KeyboardShortcut=BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
namespace CharacterBridge {
internal sealed partial class WorkshopRuntime {
 ConfigEntry<bool> liveStats;
 ConfigEntry<int> sampleSeconds;
 ConfigEntry<string> comparison;
 ConfigEntry<KeyboardShortcut> compareKey;
 FrameBench bench;
 FrameSample frameWork;
 readonly FrameTrace stages=new();
 Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<FrameTiming> timings;
 ulong lastGpuStamp;
 bool timerUnavailable;
 readonly Dictionary<int,(Vector3 position,Quaternion rotation,float fov)> benchmarkViews=new Dictionary<int,(Vector3,Quaternion,float)>();
 long previousTick;
 string liveText="",notice="";
 float nextHud,noticeUntil;
 double hudMs;
 int hudFrames;
 GUIStyle diagnosticStyle;
 volatile string writtenReport;
 volatile bool writing;
 internal bool ObserveFrames=>diagnosticsEnabled&&(bench!=null||liveStats?.Value==true);
 internal bool UsePortrait2=>!Rendering.SharingFailed&&(bench?.Shared??Rendering.Shared);
 internal FrameBench Comparison=>bench;
 internal bool UseLocal=>bench?.UseLocal(Rendering.Local)??Rendering.Local;
 void SetupDiagnostics(){
  liveStats=General("诊断","显示帧时间",false,"左上角显示实时 FPS、整帧耗时及角色合成数据。基准测试期间自动显示。");
  comparison=General("诊断","对照项目",FrameBench.All,new ConfigDescription("整体优化对比独立和共享合成。单项对照均启用 Portrait 2.0。分区对照需要两个分开的预览角色，阴影对照需要清晰档、角色距离分级和中远景战局机位。",new AcceptableValueList<string>(FrameBench.All,FrameBench.Local,FrameBench.Pool,FrameBench.Partition,FrameBench.Shadows)));
  compareKey=General("诊断","对照测试",new KeyboardShortcut(KeyCode.F8,KeyCode.LeftControl),"固定场景后按一次开始 A/B/B/A 对照，再按取消。按「对照项目」选择两组差异。报告在 BepInEx/CharacterBridge/Benchmarks。");
  sampleSeconds=General("诊断","每轮采样秒数",8,new ConfigDescription("每轮另含 2 秒预热。四轮结束后自动恢复当前设置。",new AcceptableValueRange<int>(4,30)));
 }
 internal void ObserveCamera(OverviewRuntime overview, Camera cam,long start){
  try{ReadCamera(overview,cam,start);}
  catch(Exception e){DiagnosticFault(e);}
 }
 void ReadCamera(OverviewRuntime overview, Camera cam,long start){
  frameWork.PrepareMs+=(Clock.GetTimestamp()-start)*1000d/Clock.Frequency;
  int count=0;
  foreach(var pack in overview.ActiveRoles){
   var fx=pack.Current?.Effect;
   // Shared followers contribute meshes and identity to both rounds, but
   // only the leader owns a render target and a resolve.
   if(fx==null||fx.LastDraws==0||fx.LastSamples<=0)continue;
   if(!fx.ReadWork(cam,out var bytes,out var pixels)){
    if(!fx.SharedWith(cam))continue;
   }else{
    frameWork.Targets++;
    frameWork.Bytes+=bytes;
    frameWork.Pixels+=pixels;
    if(fx.Temporary(cam))frameWork.Pooled++;
    frameWork.ExtraRegions+=fx.Regions(cam)-1;
    switch(fx.ResolveFor(cam)){
     case Portrait.ResolveMode.Shader:frameWork.ShaderClips++;break;
     case Portrait.ResolveMode.Scissor:frameWork.NativeClips++;break;
    }
   }
   frameWork.BodyPixels+=fx.BodyPixels;
   frameWork.HeadPixels+=fx.HeadPixels;
   frameWork.Casters+=fx.CasterDraws;
   frameWork.Add(unchecked((int)pack.file.Crc));
   count+=fx.LastDraws;
  }
  if(count==0)return;
  frameWork.Cameras++;
  frameWork.Draws+=count;
  int key=cam.GetEntityId().GetHashCode();
  frameWork.Add(key);frameWork.Add(count);
  frameWork.Add(PortraitPlatform.Scaled?cam.scaledPixelWidth:cam.pixelWidth);
  frameWork.Add(PortraitPlatform.Scaled?cam.scaledPixelHeight:cam.pixelHeight);
  var target=cam.targetTexture;
  frameWork.Add(target?PortraitPlatform.Samples(target):0);
  if(bench!=null&&!bench.Warming){
   var tr=cam.transform;
   if(!benchmarkViews.TryGetValue(key,out var initial))benchmarkViews.Add(key,(tr.position,tr.rotation,cam.fieldOfView));
   else if((tr.position-initial.position).sqrMagnitude>.04f||Quaternion.Angle(tr.rotation,initial.rotation)>3f||Math.Abs(cam.fieldOfView-initial.fov)>1)
    frameWork.Moved=true;
  }
 }
 internal void ObserveLens(Camera cam,RenderTexture shared){
  try{ReadLens(cam,shared);}
  catch(Exception e){DiagnosticFault(e);}
 }
 void ReadLens(Camera cam,RenderTexture shared){
  frameWork.Lens=true;
  frameWork.Add(7919);
  if(shared)return;
  long pixels=(long)cam.pixelWidth*cam.pixelHeight;
  frameWork.Targets++;frameWork.Pixels+=pixels;frameWork.Bytes+=pixels*4;
 }
 void ReadTimers(){
  if(timerUnavailable)return;
  try{
   if(!FrameTimingManager.IsFeatureEnabled()){timerUnavailable=true;return;}
   timings??=new(1);
   FrameTimingManager.CaptureFrameTimings();
   if(FrameTimingManager.GetLatestTimings(1,timings)==0)return;
   var t=timings[0];
   if(t.frameStartTimestamp==0||t.frameStartTimestamp==lastGpuStamp)return;
   lastGpuStamp=t.frameStartTimestamp;
   frameWork.GpuMs=t.gpuFrameTime;frameWork.MainMs=t.cpuMainThreadFrameTime;
   frameWork.RenderMs=t.cpuRenderThreadFrameTime;
  }catch(Exception){timerUnavailable=true;}
 }
 void Notice(string text,float seconds=6){notice=text;noticeUntil=Time.unscaledTime+seconds;}
 internal void CancelBenchmark(string reason){
  stages.Cancel();
  if(bench==null)return;
  bench=null;
  benchmarkViews.Clear();
  log("Portrait comparison cancelled / "+reason);
  Notice("A/B cancelled   |   Original settings restored");
 }
 void StopDiagnostics(){
  CancelBenchmark("插件关闭");
  previousTick=0;frameWork=default;liveText="";hudFrames=0;hudMs=0;
 }
 void DiagnosticTick(){
  var result=writtenReport;
  if(result!=null){
   writtenReport=null;
   if(result.StartsWith("!")){log(result);Notice("A/B report failed   |   See BepInEx log",10);}
   else{log("Portrait report "+result);Notice(result.Substring(result.IndexOf('|')+1),15);}
  }
  if(Application.isFocused&&!Blocks&&compareKey.Value.IsDown()&&!TypingInGame()){
   if(bench!=null){CancelBenchmark("手动取消");return;}
   if(writing){Notice("Saving previous report");return;}

   if(Rendering.SharingFailed){Notice("Shared composite unavailable after rendering fallback",10);return;}
   if(comparison.Value==FrameBench.Shadows&&(!Rendering.Style.lod||Rendering.Style.quality!="清晰")){
    Notice("Shadow comparison requires distance LOD and normal shadow quality",10);
    return;
   }
   if((comparison.Value==FrameBench.Local||comparison.Value==FrameBench.Partition)&&!PortraitPlatform.LocalAvailable){
    Notice("Local composite unavailable in this player",10);
    log("Portrait comparison skipped / 当前游戏不支持局部合成");
    return;
   }
   bench=new FrameBench(sampleSeconds.Value){Project=comparison.Value};
   benchmarkViews.Clear();
   hudFrames=0;hudMs=0;frameWork=default;previousTick=0;
   nextHud=0;noticeUntil=0;
   log("Portrait A/B/B/A started / "+comparison.Value);
  }
  if(bench!=null&&(!diagnosticsEnabled||!Application.isFocused)){
   CancelBenchmark("角色替换关闭、渲染回退或失焦");return;
  }
  if(!ObserveFrames){if(previousTick!=0){previousTick=0;frameWork=default;hudFrames=0;hudMs=0;}return;}
  long now=Clock.GetTimestamp();
  if(previousTick!=0){
   frameWork.Ms=(now-previousTick)*1000d/Clock.Frequency;
   frameWork.Frame=Time.frameCount-1;
   ReadTimers();
   hudFrames++;hudMs+=frameWork.Ms;
   if(bench!=null){
     frameWork.Stages=stages.End();
    frameWork.Add(Screen.width);frameWork.Add(Screen.height);
    frameWork.Add(Application.targetFrameRate);frameWork.Add(QualitySettings.vSyncCount);
    frameWork.Add(Rendering.Style.quality.GetHashCode());frameWork.Add(Rendering.Style.shadows.GetHashCode());
    frameWork.Add(Rendering.Local?1:0);frameWork.Add(Rendering.SmoothLenses?1:0);
     frameWork.Add(Rendering.Transient?1:0);frameWork.Add(Rendering.Partition?1:0);
     frameWork.Add(Rendering.Style.adaptiveShadows?1:0);frameWork.Add(Rendering.Style.lod?1:0);
    bench.Step(frameWork);
    if(bench.Done){
     var completed=bench;
     bench=null;
     benchmarkViews.Clear();
     ExportBenchmark(completed);
    }
   }
   if(Time.unscaledTime>=nextHud&&hudMs>0){
    nextHud=Time.unscaledTime+.35f;
    string phase=bench==null?"":$"   ABBA {bench.Phase+1}/4 {(bench.Optimized?"B":"A")} {(bench.Warming?"warm":"record")} {bench.Remaining:F1}s";
    liveText=$"FPS {1000*hudFrames/hudMs:F1}    {hudMs/hudFrames:F2} ms    {(UsePortrait2?"P2":"Classic")}{phase}\n"+
      $"Portrait {frameWork.Draws} meshes   {frameWork.Targets} targets   {frameWork.Pixels/1e6:F2} MP   {frameWork.Bytes/1048576d:F1} MiB   CPU prep {frameWork.PrepareMs:F3} ms";
    hudMs=0;hudFrames=0;
   }
  }
  previousTick=now;frameWork=default;
  if(bench!=null)stages.Begin(player:true);
 }
 void ExportBenchmark(FrameBench completed){
  var root=Path.Combine(BepInEx.Paths.BepInExRootPath,"CharacterBridge","Benchmarks");
  string label=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
  var file=Path.Combine(root,label);
  var header=$"CharacterBridge {typeof(WorkshopRuntime).Assembly.GetName().Version}   {label}   {Screen.width}x{Screen.height}   {SystemInfo.graphicsDeviceType}\n"+
   $"GPU {SystemInfo.graphicsDeviceName}   CPU {SystemInfo.processorType}\n"+
   $"每轮 {completed.Duration/1000:F0} 秒，另预热 2 秒   对照项目 {completed.Project}   平滑镜片 {Rendering.SmoothLenses}\n"+
   $"基准配置   局部合成 {Rendering.Local}   临时颜色缓冲 {Rendering.Transient}   分区捕获 {Rendering.Partition}   远景自阴影分级 {Rendering.Style.adaptiveShadows}   角色距离分级 {Rendering.Style.lod}\n"+
   $"VSync={QualitySettings.vSyncCount}   targetFrameRate={Application.targetFrameRate}   可能另有游戏或驱动限帧";
  if(QualitySettings.vSyncCount>0||Application.targetFrameRate>0)header+="\n检测到同步或帧率上限设置。接近上限时请重点看 GPU 耗时、P95 和提交成本。";
  Notice("A/B complete   |   Saving report...");
  writing=true;
  ThreadPool.QueueUserWorkItem(state=>{
   try{
    var text=completed.Report(header,out string summary);
    Directory.CreateDirectory(root);
    using(var writer=new StreamWriter(file+".csv",false,new UTF8Encoding(false)))completed.Csv(writer);
    File.WriteAllText(file+".txt",text,new UTF8Encoding(true));
    writtenReport=file+".txt |"+summary+"\nBepInEx/CharacterBridge/Benchmarks/"+label+".txt";
   }catch(Exception ex){writtenReport="! "+ex.Message;}
   finally{writing=false;}
  });
 }
 void DiagnosticOverlay(){
  if(Event.current.type!=EventType.Repaint)return;
  var content=Time.unscaledTime<noticeUntil?notice:ObserveFrames?liveText:null;
  if(string.IsNullOrEmpty(content))return;
  if(diagnosticStyle==null)diagnosticStyle=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleLeft,fontSize=15,padding=new RectOffset(12,10,5,5)};
  var prior=GUI.color;
  GUI.color=Color.white;
  GUI.Box(new Rect(16,16,Mathf.Min(Screen.width-32,740),56),content,diagnosticStyle);
  GUI.color=prior;
 }
}
}
