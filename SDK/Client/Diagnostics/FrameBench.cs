using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CharacterBridge.Diagnostics {
 // A single LateUpdate interval. Times are inclusive. Camera collection
 // can contain a deferred pose, while a dance can run during world tick.
 internal struct StageSample {
  public double World,Collect,Draw,Finish,Pose,Fit,Refresh,Animation,Cloth,Secondary,Pmx,Optics,Gaze,HandsTime,Speech,Weather;
  public double MotionSetup,MotionChains,MotionFit,MotionPanels,MotionContacts,MotionArms,MotionWrite;
  public double MotionBefore,MotionAfter,MotionUpper,MotionHem;
  public long MotionFitCycles,ThreadCycles,HeapStart,HeapEnd;
  public int WristSamples;
  public double WristDelta;
  public int MotionSteps,MotionNodes,MotionCandidates,MotionPushes,MotionSweeps,MotionPairs,MotionPasses;
  public double GcPause;
  public long Allocated;
  public int Refreshes,Gen0,Gen1,Gen2;
  public bool Hands,Body,Action;
  public string Route=>Hands&&Body?"mixed":Action?"action":Hands?"hands":Body?"body":"other";
  public const string Columns="route,world_tick_ms,collect_ms,draw_ms,finish_ms,pose_ms,fit_ms,refresh_ms,refresh_count,animation_ms,cloth_ms,secondary_ms,pmx_ms,optics_ms,gaze_ms,thread_alloc_bytes,dotnet_pause_ms,gen0,gen1,gen2,hands_ms,speech_ms,weather_ms,motion_setup_ms,motion_chains_ms,motion_fit_ms,motion_panels_ms,motion_contacts_ms,motion_arms_ms,motion_write_ms,motion_steps,motion_nodes,motion_candidates,motion_pushes,motion_sweeps,motion_pairs,motion_passes,motion_before_ms,motion_after_ms,motion_upper_ms,motion_hem_ms,motion_fit_cycles,thread_cycles,il2cpp_start_bytes,il2cpp_end_bytes,wrist_samples,wrist_late_mm";
  public string Csv()=>FormattableString.Invariant($"{Route},{World:F4},{Collect:F4},{Draw:F4},{Finish:F4},{Pose:F4},{Fit:F4},{Refresh:F4},{Refreshes},{Animation:F4},{Cloth:F4},{Secondary:F4},{Pmx:F4},{Optics:F4},{Gaze:F4},{Allocated},{GcPause:F4},{Gen0},{Gen1},{Gen2},{HandsTime:F4},{Speech:F4},{Weather:F4},{MotionSetup:F4},{MotionChains:F4},{MotionFit:F4},{MotionPanels:F4},{MotionContacts:F4},{MotionArms:F4},{MotionWrite:F4},{MotionSteps},{MotionNodes},{MotionCandidates},{MotionPushes},{MotionSweeps},{MotionPairs},{MotionPasses},{MotionBefore:F4},{MotionAfter:F4},{MotionUpper:F4},{MotionHem:F4},{MotionFitCycles},{ThreadCycles},{HeapStart},{HeapEnd},{WristSamples},{WristDelta:F4}");
 }

 // Only active while recording. No actor or camera references survive a tick.
 internal sealed class FrameTrace {
  [ThreadStatic] internal static FrameTrace Current;
  internal StageSample Work;
  internal readonly MotionProfile Motion=new();
  internal void AddMotion(){
   Work.MotionSteps++;Work.MotionPasses+=Motion.Passes;Work.MotionNodes+=Motion.Nodes;
   Work.MotionSetup+=Motion.Setup;Work.MotionChains+=Motion.Chains;
   Work.MotionBefore+=Motion.Before;Work.MotionAfter+=Motion.After;
   Work.MotionUpper+=Motion.Upper;Work.MotionHem+=Motion.Hem;
   Work.MotionFitCycles+=Motion.FitCycles;
   Work.MotionFit+=Motion.Fit;Work.MotionPanels+=Motion.Panels;
   Work.MotionContacts+=Motion.Contacts;Work.MotionArms+=Motion.Arms;
   Work.MotionWrite+=Motion.Write;
   Work.MotionCandidates+=Motion.Candidates;Work.MotionPushes+=Motion.Pushes;
   Work.MotionSweeps+=Motion.Sweeps;Work.MotionPairs+=Motion.Pairs;
  }
  // Only enabled in a real player during a benchmark. Zero means unavailable.
  // The thread pseudo-handle is used on the calling thread and is never owned.
  [System.Runtime.InteropServices.DllImport("kernel32.dll")]
  static extern IntPtr GetCurrentThread();
  [System.Runtime.InteropServices.DllImport("kernel32.dll")]
  static extern bool QueryThreadCycleTime(IntPtr thread,out ulong cycles);
  static bool noCycles,noHeap;
  static long ReadCycles(){
   if(noCycles)return 0;
   try{
    if(QueryThreadCycleTime(GetCurrentThread(),out var result))return (long)result;
   }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   noCycles=true;return 0;
  }
  static long ReadHeap(){
   if(noHeap)return 0;
   try{return Math.Max(0,Il2CppInterop.Runtime.IL2CPP.il2cpp_gc_get_used_size());}
   catch(DllNotFoundException){}catch(EntryPointNotFoundException){}catch(BadImageFormatException){}
   noHeap=true;return 0;
  }
  long allocation,cycles;
  TimeSpan pause;
  int gen0,gen1,gen2;
  internal static long Start()=>Current==null?0:System.Diagnostics.Stopwatch.GetTimestamp();
  internal static double Since(long start)=>(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000d/System.Diagnostics.Stopwatch.Frequency;
  internal void Begin(bool player=false){
   Work=default;
   Motion.ReadCycles=player?ReadCycles:null;
   if(player)Work.HeapStart=ReadHeap();
   cycles=player?ReadCycles():0;
   allocation=GC.GetAllocatedBytesForCurrentThread();
   pause=GC.GetTotalPauseDuration();
   gen0=GC.CollectionCount(0);gen1=GC.CollectionCount(1);gen2=GC.CollectionCount(2);
   Current=this;
  }
  internal void Cancel(){if(ReferenceEquals(this,Current))Current=null;}
  internal StageSample End(){
   if(!ReferenceEquals(this,Current))return default;
   Cancel();
   Work.Allocated=GC.GetAllocatedBytesForCurrentThread()-allocation;
   Work.GcPause=(GC.GetTotalPauseDuration()-pause).TotalMilliseconds;
   Work.Gen0=GC.CollectionCount(0)-gen0;Work.Gen1=GC.CollectionCount(1)-gen1;Work.Gen2=GC.CollectionCount(2)-gen2;
   if(cycles>0)Work.ThreadCycles=Math.Max(0,ReadCycles()-cycles);
   if(Work.HeapStart>0)Work.HeapEnd=ReadHeap();
   return Work;
  }
 }
 // One sample per game loop, never per camera. GPU samples, if present,
 // are delayed engine telemetry and are only compared in aggregate.
 internal struct FrameSample {
  public StageSample Stages;
  public double Ms,PrepareMs,MainMs,RenderMs,GpuMs;
  public long Pixels,Bytes;
  public int Draws,Targets,Cameras,Signature,External,Resolved,Frame;
  public int NativeClips,ShaderClips;
  public int Pooled,ExtraRegions,Casters;
  public long BodyPixels,HeadPixels;
  public bool Lens,Moved;
  public void Add(int value){unchecked{Signature=Signature*397+value;}}
 }
 internal sealed class FrameBench {
  public const double WarmMs=2000;
  public readonly double Duration;
  public int Phase {get;private set;}
  internal const string All="整体优化",Local="仅局部合成",Pool="仅临时缓冲",Partition="仅分区捕获",Shadows="仅远景阴影";
  internal string Project {get;init;}=All;
  public bool Shared=>Project!=All||Optimized;
  internal bool UseLocal(bool configured)=>Project==Local?Optimized:Project==Partition||configured;
  internal bool UsePool(bool configured)=>Project==Pool?Optimized:Project==Partition||configured;
  internal bool UsePartition(bool configured)=>Project==Partition?Optimized:Project!=Local&&Project!=Pool&&configured;
  internal bool? ShadowOverride=>Project==Shadows?Optimized:null;
  public bool Optimized=>Phase==1||Phase==2;
  public bool Done=>Phase==4;
  public double Elapsed {get;private set;}
  public bool Warming=>Elapsed<WarmMs;
  public double Remaining=>Math.Max(0,((Warming?WarmMs:WarmMs+Duration)-Elapsed)/1000);
  readonly List<FrameSample>[] data=new List<FrameSample>[4];
  public FrameBench(int seconds){
   Duration=seconds*1000;
   for(int i=0;i<4;i++)data[i]=new List<FrameSample>(seconds*480);
  }
  public void Step(FrameSample sample){
   if(Done||!(sample.Ms>0)||double.IsInfinity(sample.Ms))return;
   if(!Warming)data[Phase].Add(sample);
   Elapsed+=sample.Ms;
   if(Elapsed>=Duration+WarmMs&&data[Phase].Count>0){Phase++;Elapsed=0;}
  }
  static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
  public static string F(double v)=>v.ToString("F3",Invariant);
  internal sealed class Stats {
   public readonly int N;
   public readonly double Fps,Low,Mean,Median,P95,P99,Prepare,Targets,Pixels,MiB;
    public readonly double Pooled,ExtraRegions,Body,Head,Casters;
   public readonly string Line;
   public Stats(IEnumerable<FrameSample> frames){
    var rows=frames.ToArray();
    N=rows.Length;
    var ms=rows.Select(x=>x.Ms).OrderBy(x=>x).ToArray();
    double Q(double q)=>ms[(int)Math.Ceiling(q*N)-1];
    Mean=ms.Average();Fps=1000/Mean;
    Median=Q(.50);P95=Q(.95);P99=Q(.99);
    Low=1000/ms.Skip(N-(int)Math.Ceiling(N*.01)).Average();
    Prepare=rows.Average(x=>x.PrepareMs);
    Targets=rows.Average(x=>x.Targets);
    Pixels=rows.Average(x=>x.Pixels)/1e6;
    MiB=rows.Average(x=>x.Bytes)/1048576;
    Pooled=rows.Average(x=>x.Pooled);
    ExtraRegions=rows.Average(x=>x.ExtraRegions);
    Body=rows.Average(x=>x.BodyPixels)/1e6;
    Head=rows.Average(x=>x.HeadPixels)/1e6;
    Casters=rows.Average(x=>x.Casters);
    string Optional(Func<FrameSample,double> select){
     var observed=rows.Select(select).Where(t=>t>0&&t<10000).ToArray();
     return observed.Length==0?"N/A":F(observed.Average())+" ms ("+observed.Length+"/"+N+")";
    }
    Line=$"{N} 帧   FPS {F(Fps)}   1% Low {F(Low)}   平均 {F(Mean)} ms   P50 {F(Median)}   P95 {F(P95)}   P99 {F(P99)}   最大 {F(ms[N-1])} ms\n"+
         $"  >16.67 ms {ms.Count(t=>t>1000d/60)} 帧   >33.33 ms {ms.Count(t=>t>1000d/30)} 帧   Portrait 提交准备 {F(Prepare)} ms\n"+
         $"  主线程 {Optional(x=>x.MainMs)}   渲染线程 {Optional(x=>x.RenderMs)}   GPU {Optional(x=>x.GpuMs)}\n"+
         $"  每帧平均目标数 {F(Targets)}   计划合成区域 {F(Pixels)} MP   逻辑颜色缓冲量 {F(MiB)} MiB\n"+
         $"  每帧池化目标 {F(Pooled)}   共享附加区域 {F(ExtraRegions)}   身体阴影 {F(Body)} MP   头部阴影 {F(Head)} MP   投影绘制 {F(Casters)}\n"+
         $"  累计提交 {rows.Sum(x=>x.Targets)}   原生裁剪 {rows.Sum(x=>x.NativeClips)}   着色器裁剪 {rows.Sum(x=>x.ShaderClips)}";
   }
  }
  public string Report(string header,out string summary){
   if(!Done)throw new InvalidOperationException("Incomplete benchmark");
   var a=new Stats(data[0].Concat(data[3]));
   var b=new Stats(data[1].Concat(data[2]));
   var rounds=data.Select(s=>new Stats(s)).ToArray();
   double gain=a.Mean-b.Mean;
   double spread=Math.Max(Math.Abs(rounds[0].Mean-rounds[3].Mean),Math.Abs(rounds[1].Mean-rounds[2].Mean));
   var flat=data.SelectMany(s=>s);
   bool same=flat.All(x=>x.Signature==data[0][0].Signature);
   bool observed=flat.All(x=>x.Targets>0&&x.Draws>0);
   bool resolved=flat.All(x=>x.External==x.Resolved);
   var notes=new List<string>();
   if(flat.Any(x=>x.Stages.Route!=data[0][0].Stages.Route))notes.Add("战局显示状态发生变化，分组结果仅供排查");
   if(!observed)notes.Add("存在没有 Portrait 的帧，请选角色持续可见的场景");
   if(!same)notes.Add("相机、尺寸或可见角色发生变化，请固定场景复测");
   if(flat.Any(x=>x.Moved))notes.Add("相机位置、朝向或视野发生明显改变");
   if(!resolved)notes.Add("外部合成回调缺失或重复");
   if(rounds.Any(s=>s.N<120))notes.Add("单轮不足 120 帧");
   if(flat.Any(x=>x.Ms>500))notes.Add("存在超过 500 ms 的停顿");
   bool comparable=notes.Count==0;
   bool noChange=Math.Abs(a.Targets-b.Targets)<.001&&Math.Abs(a.Pixels-b.Pixels)<.001&&
    Math.Abs(a.Pooled-b.Pooled)<.001&&Math.Abs(a.ExtraRegions-b.ExtraRegions)<.001&&
    Math.Abs(a.Body-b.Body)<.001&&Math.Abs(a.Head-b.Head)<.001&&Math.Abs(a.Casters-b.Casters)<.001;
   if(noChange)notes.Add("两种模式的缓冲使用、合成面积和阴影工作量相同，当前场景可能没有触发优化");
   bool noisy=Math.Abs(gain)<=Math.Max(.02,spread);
   string verdict=!comparable?"场景不稳定或样本无效":noChange?"未检测到渲染工作量变化":noisy?"差异未超过轮次波动":gain>0?"B 平均帧耗时更低":"A 平均帧耗时更低";
   string result=!comparable?"Unstable sample":noChange?"Same workload":noisy?"Within noise":"See report";
   summary=$"A {F(a.Mean)} ms   B {F(b.Mean)} ms   A-B {F(gain)} ms   |   {result}";
   var sb=new StringBuilder(header).AppendLine().AppendLine(summary).AppendLine(verdict);
   sb.AppendLine($"平均帧耗时变化 (B−A)/A = {F(-gain*100/a.Mean)}%   同模式轮次差最大值 {F(spread)} ms");
   foreach(string note in notes)sb.AppendLine("注意　"+note);
   sb.AppendLine().AppendLine((Project==All?"A　独立合成  ":$"A　{Project}（关闭）  ")+a.Line)
     .AppendLine((Project==All?"B　Portrait 2.0  ":$"B　{Project}（开启）  ")+b.Line);
   for(int i=0;i<4;i++)sb.AppendLine($"第 {i+1} 轮 {"ABBA"[i]}  "+rounds[i].Line);
   var routes=flat.Where(x=>x.Stages.Route!="other").GroupBy(x=>x.Stages.Route).ToArray();
   if(routes.Length!=0){
    sb.AppendLine().AppendLine("按战局显示状态汇总（跨轮次，仅用于定位）");
    foreach(var group in routes){
     var rows=group.ToArray();
     var stats=new Stats(rows);
     string Avg(Func<FrameSample,double> f)=>F(rows.Average(f));
     sb.AppendLine($"{group.Key}   {stats.N} 帧   FPS {F(stats.Fps)}   P95 {F(stats.P95)} ms   P99 {F(stats.P99)} ms   相机准备 {F(stats.Prepare)} ms");
     sb.AppendLine($"  每帧均值 ms   战局更新 {Avg(x=>x.Stages.World)}   收集 {Avg(x=>x.Stages.Collect)}   绘制准备 {Avg(x=>x.Stages.Draw)}   收尾 {Avg(x=>x.Stages.Finish)}");
     sb.AppendLine($"  姿态 {Avg(x=>x.Stages.Pose)}   骨骼与装备 {Avg(x=>x.Stages.Fit)}   动画与脚部 {Avg(x=>x.Stages.Animation)}   布料 {Avg(x=>x.Stages.Cloth)}   次级运动 {Avg(x=>x.Stages.Secondary)}   PMX {Avg(x=>x.Stages.Pmx)}   眼部 {Avg(x=>x.Stages.Optics)}   注视 {Avg(x=>x.Stages.Gaze)}");
     if(rows.Any(x=>x.Stages.MotionSteps>0)){
      sb.AppendLine($"  次级运动每帧均值 ms   准备及角色前处理 {Avg(x=>x.Stages.MotionSetup)}   骨骼链 {Avg(x=>x.Stages.MotionChains)}   角色后处理与贴合 {Avg(x=>x.Stages.MotionFit)}   布片碰撞 {Avg(x=>x.Stages.MotionPanels)}   挂件与骨链碰撞 {Avg(x=>x.Stages.MotionContacts)}   前臂 {Avg(x=>x.Stages.MotionArms)}");
      sb.AppendLine($"  准备中的角色预处理 {Avg(x=>x.Stages.MotionBefore)} ms   贴合细分 ms   角色后处理 {Avg(x=>x.Stages.MotionAfter)}   上身接触 {Avg(x=>x.Stages.MotionUpper)}   下摆 {Avg(x=>x.Stages.MotionHem)}");
      if(rows.Any(x=>x.Stages.WristSamples>0))
       sb.AppendLine($"  延后采样 {rows.Sum(x=>x.Stages.WristSamples)} 次   主手相对角色根节点的最大位移 {F(rows.Max(x=>x.Stages.WristDelta))} mm");
      sb.AppendLine($"  碰撞写回 {Avg(x=>x.Stages.MotionWrite)} ms（已计入碰撞）   步数 {rows.Sum(x=>x.Stages.MotionSteps)}   节点更新 {rows.Sum(x=>x.Stages.MotionNodes)}   接触轮数 {rows.Sum(x=>x.Stages.MotionPasses)}   候选 {rows.Sum(x=>x.Stages.MotionCandidates)}   推开 {rows.Sum(x=>x.Stages.MotionPushes)}   扫掠 {rows.Sum(x=>x.Stages.MotionSweeps)}   配对 {rows.Sum(x=>x.Stages.MotionPairs)}");
     }
     sb.AppendLine($"  第一人称手臂 {Avg(x=>x.Stages.HandsTime)}   语音 {Avg(x=>x.Stages.Speech)}   环境 {Avg(x=>x.Stages.Weather)} ms");
     sb.AppendLine($"  装备刷新 {rows.Sum(x=>x.Stages.Refreshes)} 次   主线程托管分配均值 {Avg(x=>x.Stages.Allocated/1024d)} KiB   .NET GC 暂停合计 {F(rows.Sum(x=>x.Stages.GcPause))} ms");
     foreach(var x in rows.OrderByDescending(x=>x.Ms).Take(3))
      sb.AppendLine($"  慢帧 {x.Frame}   总计 {F(x.Ms)}   准备 {F(x.PrepareMs)}   姿态 {F(x.Stages.Pose)}   刷新 {F(x.Stages.Refresh)}   次级运动 {F(x.Stages.Secondary)}   骨骼链 {F(x.Stages.MotionChains)}   碰撞 {F(x.Stages.MotionPanels+x.Stages.MotionContacts)}   贴合 {F(x.Stages.MotionFit)}   贴合线程周期 {x.Stages.MotionFitCycles}   .NET 暂停 {F(x.Stages.GcPause)} ms");
    }
    sb.AppendLine("hands 为第一人称，body 为外部全身，action 为战局动作，mixed 为混合帧。阶段包含子项，不能相加。姿态可能位于战局更新或收集内。GC 为整进程 .NET 暂停，不含 Unity 原生回收。");
    sb.AppendLine("线程周期及 IL2CPP 堆读数为 0 时表示不可用或没有样本。周期受频率和调度影响。堆读数是整个游戏的已用字节，下降不能单独证明回收暂停。");
   }
   sb.AppendLine("帧耗时按连续 LateUpdate 的实际时间差统计，包含等待和限帧。1% Low 为最慢 1% 帧平均耗时的倒数。");
   sb.AppendLine("相机提交准备含角色收集、延迟姿态、绘制指令构建和收尾。线程和 GPU 为 Unity 可用的延迟整帧样本，括号内为覆盖帧数。N/A 表示无有效计时。");
   sb.AppendLine("目标数、区域与颜色缓冲量按相机提交累计，按每像素 4 字节乘采样数估算，不含驱动缓存、阴影和额外解析表面。并非显存峰值。");
   sb.AppendLine("A/B 只切换 Portrait 优化。波动提示用于筛查，请结合 P95、锁帧限制和重复测试判断。");
   return sb.ToString();
  }
  public void Csv(TextWriter writer){
    writer.WriteLine("round,mode,frame,frame_ms,prepare_ms,main_ms,render_ms,gpu_ms,cameras,draws,targets,composite_pixels,color_bytes,lens,external,applied,movement,signature,native_clips,shader_clips,pooled_targets,extra_regions,body_shadow_pixels,head_shadow_pixels,shadow_draws,"+StageSample.Columns);
   string Optional(double x)=>x>0?F(x):"";
   for(int i=0;i<4;i++)foreach(var x in data[i])
    writer.WriteLine($"{i+1},{"ABBA"[i]},{x.Frame},{F(x.Ms)},{F(x.PrepareMs)},{Optional(x.MainMs)},{Optional(x.RenderMs)},{Optional(x.GpuMs)},{x.Cameras},{x.Draws},{x.Targets},{x.Pixels},{x.Bytes},{(x.Lens?1:0)},{x.External},{x.Resolved},{(x.Moved?1:0)},{x.Signature},{x.NativeClips},{x.ShaderClips},{x.Pooled},{x.ExtraRegions},{x.BodyPixels},{x.HeadPixels},{x.Casters},{x.Stages.Csv()}");
  }
 }
}
