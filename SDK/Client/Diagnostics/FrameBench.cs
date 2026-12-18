using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace com.volcano.characterbridge.Diagnostics {
 // One sample per game loop, never per camera. GPU samples, if present,
 // are delayed engine telemetry and are only compared in aggregate.
 internal struct FrameSample {
  public double Ms,PrepareMs,MainMs,RenderMs,GpuMs;
  public long Pixels,Bytes;
  public int Draws,Targets,Cameras,Signature,External,Resolved,Frame;
  public bool Lens,Moved;
  public void Add(int value){unchecked{Signature=Signature*397+value;}}
 }
 internal sealed class FrameBench {
  public const double WarmMs=2000;
  public readonly double Duration;
  public int Phase {get;private set;}
  public bool LocalOnly {get;set;}
  public bool Shared=>LocalOnly||Optimized;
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
    string Optional(Func<FrameSample,double> select){
     var observed=rows.Select(select).Where(t=>t>0&&t<10000).ToArray();
     return observed.Length==0?"N/A":F(observed.Average())+" ms ("+observed.Length+"/"+N+")";
    }
    Line=$"{N} 帧   FPS {F(Fps)}   1% Low {F(Low)}   平均 {F(Mean)} ms   P50 {F(Median)}   P95 {F(P95)}   P99 {F(P99)}   最大 {F(ms[N-1])} ms\n"+
         $"  >16.67 ms {ms.Count(t=>t>1000d/60)} 帧   >33.33 ms {ms.Count(t=>t>1000d/30)} 帧   Portrait 提交准备 {F(Prepare)} ms\n"+
         $"  主线程 {Optional(x=>x.MainMs)}   渲染线程 {Optional(x=>x.RenderMs)}   GPU {Optional(x=>x.GpuMs)}\n"+
         $"  每帧平均目标数 {F(Targets)}   计划合成区域 {F(Pixels)} MP   逻辑颜色缓冲量 {F(MiB)} MiB";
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
   if(!observed)notes.Add("存在没有 Portrait 的帧，请选角色持续可见的场景");
   if(!same)notes.Add("相机、尺寸或可见角色发生变化，请固定场景复测");
   if(flat.Any(x=>x.Moved))notes.Add("相机位置、朝向或视野发生明显改变");
   if(!resolved)notes.Add("外部合成回调缺失或重复");
   if(rounds.Any(s=>s.N<120))notes.Add("单轮不足 120 帧");
   if(flat.Any(x=>x.Ms>500))notes.Add("存在超过 500 ms 的停顿");
   bool comparable=notes.Count==0;
   bool noChange=Math.Abs(a.Targets-b.Targets)<.001&&Math.Abs(a.Pixels-b.Pixels)<.001;
   if(noChange)notes.Add("两种模式的目标数量和合成面积相同，当前场景可能没有触发优化");
   bool noisy=Math.Abs(gain)<=Math.Max(.02,spread);
   string verdict=!comparable?"场景不稳定或样本无效":noChange?"未检测到合成工作量变化":noisy?"差异未超过轮次波动":gain>0?"B 平均帧耗时更低":"A 平均帧耗时更低";
   string result=!comparable?"Unstable sample":noChange?"Same workload":noisy?"Within noise":"See report";
   summary=$"A {F(a.Mean)} ms   B {F(b.Mean)} ms   A-B {F(gain)} ms   |   {result}";
   var sb=new StringBuilder(header).AppendLine().AppendLine(summary).AppendLine(verdict);
   sb.AppendLine($"平均帧耗时变化 (B−A)/A = {F(-gain*100/a.Mean)}%   同模式轮次差最大值 {F(spread)} ms");
   foreach(string note in notes)sb.AppendLine("注意　"+note);
   sb.AppendLine().AppendLine((LocalOnly?"A　Portrait 2.0 全屏合成  ":"A　独立合成  ")+a.Line)
     .AppendLine((LocalOnly?"B　Portrait 2.0 局部合成  ":"B　Portrait 2.0  ")+b.Line);
   for(int i=0;i<4;i++)sb.AppendLine($"第 {i+1} 轮 {"ABBA"[i]}  "+rounds[i].Line);
   sb.AppendLine("帧耗时按连续 LateUpdate 的实际时间差统计，包含等待和限帧。1% Low 为最慢 1% 帧平均耗时的倒数。");
   sb.AppendLine("提交准备只计 CPU 构建 Portrait 指令的时间。线程和 GPU 为 Unity 可用的延迟整帧样本，括号内为覆盖帧数。N/A 表示无有效计时。");
   sb.AppendLine("目标数、区域与颜色缓冲量按相机提交累计，按每像素 4 字节乘采样数估算，不含驱动缓存、阴影和额外解析表面。并非显存峰值。");
   sb.AppendLine("A/B 只切换 Portrait 优化。波动提示用于筛查，请结合 P95、锁帧限制和重复测试判断。");
   return sb.ToString();
  }
  public void Csv(TextWriter writer){
   writer.WriteLine("round,mode,frame,frame_ms,prepare_ms,main_ms,render_ms,gpu_ms,cameras,draws,targets,composite_pixels,color_bytes,lens,external,applied,movement,signature");
   string Optional(double x)=>x>0?F(x):"";
   for(int i=0;i<4;i++)foreach(var x in data[i])
    writer.WriteLine($"{i+1},{"ABBA"[i]},{x.Frame},{F(x.Ms)},{F(x.PrepareMs)},{Optional(x.MainMs)},{Optional(x.RenderMs)},{Optional(x.GpuMs)},{x.Cameras},{x.Draws},{x.Targets},{x.Pixels},{x.Bytes},{(x.Lens?1:0)},{x.External},{x.Resolved},{(x.Moved?1:0)},{x.Signature}");
  }
 }
}
