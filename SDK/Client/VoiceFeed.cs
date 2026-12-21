using System;
using System.Diagnostics;
using Dissonance.Audio.Capture;

namespace com.volcano.characterbridge {
internal sealed class VoiceFeed:IMicrophoneSubscriber {
  readonly object gate=new object();
  readonly float[] ring=new float[2048];
  int cursor,count,rate;
  long received;
  bool closed;
  void Clear(){cursor=count=rate=0;received=0;Array.Clear(ring,0,ring.Length);}
  public void Reset(){lock(gate)Clear();}
  public void Close(){lock(gate){closed=true;Clear();}}
  public void ReceiveMicrophoneData(ArraySegment<float> input,NAudio.Wave.WaveFormat format){
   if(input.Array==null||format==null||format.Channels<1||input.Count<format.Channels||format.SampleRate<8000)return;
   lock(gate){
    if(closed)return;
    long now=Stopwatch.GetTimestamp();
    if(rate!=format.SampleRate||now-received>Stopwatch.Frequency/8)Clear();
    rate=format.SampleRate;
    int step=format.Channels,end=input.Offset+input.Count;
    for(int i=input.Offset;i+step<=end;i+=step){
     ring[cursor]=input.Array[i];cursor=(cursor+1)%ring.Length;
     if(count<ring.Length)count++;
    }
    received=now;
   }
  }
  public int Read(float[] dst,out int hz){
   lock(gate){
    hz=rate;
    if(closed||count==0||Stopwatch.GetTimestamp()-received>Stopwatch.Frequency/10)return 0;
    int n=Math.Min(count,dst.Length),start=(cursor+ring.Length-n)%ring.Length;
    int first=Math.Min(n,ring.Length-start);
    Array.Copy(ring,start,dst,0,first);Array.Copy(ring,0,dst,first,n-first);
    return n;
   }
  }
 }
}
