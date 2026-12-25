using System;
using UnityEngine;

namespace CharacterBridge {
// A short-time spectral envelope, not speech recognition. Buffers are private
// to a speaker. Neither the analysis nor the morph mixer allocates per frame.
public sealed class SpeechSpectrum {
 public struct Vowels {
  public float a,i,u,e,o;
  public float Sum=>a+i+u+e+o;
  public Vowels Scale(float gain)=>new Vowels{a=a*gain,i=i*gain,u=u*gain,e=e*gain,o=o*gain};
 }
 const int Bands=66,Capacity=2048;
 readonly float[] samples=new float[Capacity],window=new float[Capacity];
 readonly float[] coeff=new float[Bands],power=new float[Bands];
 int length,rate;
 public void Clear(){Array.Clear(samples,0,samples.Length);Array.Clear(power,0,power.Length);}
 void Configure(int count,int hz){
  if(length==count&&rate==hz)return;
  length=count;rate=hz;
  for(int j=0;j<count;j++)window[j]=.5f-.5f*Mathf.Cos(2*Mathf.PI*j/(count-1));
  for(int j=0;j<Bands;j++)coeff[j]=2*Mathf.Cos(2*Mathf.PI*(j+1)*50/hz);
 }
 float Peak(int start,int end,out float strength,bool tilt=false){
  strength=0;int index=start;float best=0;
  for(int j=start;j<=end;j++){
   float value=power[j-2]+2*power[j-1]+power[j];
   // Compensate spectral tilt only when locating the second resonance.
   // Keep raw energy for voicing so high-frequency noise cannot open the jaw.
   float scale=tilt?Mathf.Min(j,52):1;
   float score=value*scale*scale;
   if(score>best){index=j;strength=value;best=score;}
  }
  return index*50;
 }
 static float Match(float first,float second,float a,float b){
  float x=(first-a)/155,y=(second-b)/320;
  return 1/(1+x*x+y*y);
 }
 public Vowels Analyze(float[] pcm,int count,int hz,float gain=1){
  if(pcm==null||count>pcm.Length||hz<8000||hz>192000||count<hz/120||!(gain>0))return default;
  int n=Math.Min(Math.Min(count,Capacity),hz/35);
  Configure(n,hz);
  float mean=0;
  for(int j=count-n;j<count;j++)mean+=pcm[j];
  mean/=n;
  float energy=0;
  for(int j=0;j<n;j++){
   float x=pcm[count-n+j]-mean;
   energy+=x*x;samples[j]=x*window[j];
  }
  float rms=Mathf.Sqrt(energy/n);
  if(!(rms*gain>.003f)||rms>4)return default;
  float total=0,high=0;
  for(int j=0;j<Bands;j++){
   float prev=0,prev2=0,k=coeff[j];
   for(int t=0;t<n;t++){
    float y=samples[t]+k*prev-prev2;prev2=prev;prev=y;
   }
   float p=Mathf.Max(0,prev*prev+prev2*prev2-k*prev*prev2);
   power[j]=p;total+=p;if(j>=56)high+=p;
  }
  if(!(total>1e-7f))return default;
  // Search separated peaks. Broader matching tolerates harmonics, pitch
  // shifts and adjacent vowels. Attenuate hiss and broadband noise.
  float f1=Peak(4,19,out float low);
  float f2=Peak(Math.Max(16,(int)(f1/50)+3),63,out float upper,true);
  float voiced=Mathf.Clamp01((low+.45f*upper)/total*2.6f-.24f);
  // Individual voice sources can be attenuated long before the listener
  // mix. Compress voiced levels above the silence gate, never the gate itself.
  float level=Mathf.Sqrt(Mathf.SmoothStep(0,1,Mathf.InverseLerp(.003f,.021f,rms*gain)));
  level*=Mathf.Lerp(.72f,1,Mathf.InverseLerp(.008f,.060f,rms*gain));
  level*=voiced*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,.75f,high/total)));
  if(level<.002f)return default;
  if(upper<.002f*low)f2=f1<450?950:1250;
  // Close rounded vowels can have merged F1/F2. Bias toward the lower
  // envelope when there is a second strong low harmonic, not the top peak.
  if(f2<=1050&&f1>=500){
   float bass=Peak(4,9,out float bassPower);
   f1=Mathf.Lerp(f1,bass,Mathf.SmoothStep(0,.75f,Mathf.InverseLerp(.1f,.7f,bassPower/low)));
  }
  var v=new Vowels{
   a=Match(f1,f2,820,1400),i=Match(f1,f2,320,2550),
   u=Match(f1,f2,350,900),e=Match(f1,f2,555,2100),o=Match(f1,f2,600,985)
  };
  v.a*=v.a;v.i*=v.i;v.u*=v.u;v.e*=v.e;v.o*=v.o;
  return v.Scale(level/v.Sum);
 }
}

// Last writer after PMX, manual expressions and action clips. Undo just our
// own contribution before the next animation sample, including on despawn.
public sealed class SpeechPose {
 readonly SkinnedMeshRenderer skin;
 readonly PmxPerformance data;
 Mesh mesh;
 readonly int[] ids={-1,-1,-1,-1,-1,-1,-1};
 readonly float[] before=new float[7],written=new float[7],current=new float[7],target=new float[7];
 int mask;
 bool available;
 public bool Available {get{Refresh();return available;}}
 internal float Contribution {
  get{
   float value=0;
   if(skin&&skin.sharedMesh==mesh)
    for(int i=0;i<5;i++)if((mask&(1<<i))!=0)
     value+=Mathf.Max(0,skin.GetBlendShapeWeight(ids[i])-before[i]);
   return value;
  }
 }
 static readonly string[][] Names={
  new[]{"あ","あ２","jaw_open_pose"},
  new[]{"い","mouth_i"},
  new[]{"う","mouth_u","phoneme_oo_pose"},
  new[]{"え","mouth_e"},
  new[]{"お","mouth_o"},
  new[]{"口横広げ","lip_corner_wide_pose"},
  new[]{"口横狭め","lip_corner_narrow_pose"}
 };
 public SpeechPose(SkinnedMeshRenderer renderer,FacePose face,PmxPerformance performance){
  skin=renderer;data=performance;Bind(face,skin?skin.sharedMesh:null);
 }
 void Bind(FacePose face,Mesh next){
  mesh=next;Array.Fill(ids,-1);
  if(!mesh){available=false;return;}
  for(int i=0;i<ids.Length;i++){
   if(data?.morphs!=null)foreach(var name in Names[i]){
    var morph=Array.Find(data.morphs,m=>m.name==name&&!string.IsNullOrEmpty(m.shape));
    if(morph!=null){ids[i]=mesh.GetBlendShapeIndex(morph.shape);if(ids[i]>=0)break;}
   }
   if(ids[i]<0&&face!=null){
    string key=i==0?"open":i==1?"i":i==2?"u":i==3?"e":i==4?"o":i==5?"wide":"narrow";
    var channel=face.channels.Find(c=>c.key==key);
    if(channel!=null&&channel.shape>=0&&channel.shape<mesh.blendShapeCount)ids[i]=channel.shape;
   }
   if(ids[i]<0)foreach(var name in Names[i]){ids[i]=mesh.GetBlendShapeIndex(name);if(ids[i]>=0)break;}
  }
  available=Array.FindIndex(ids,0,5,x=>x>=0)>=0;
 }
 void Refresh(){
  var next=skin?skin.sharedMesh:null;
  if(next==mesh)return;
  // The first-person route can replace the renderer mesh after this pose was
  // created. Discard writes for the old mesh and rebuild all vowel indices.
  mask=0;Array.Clear(current,0,current.Length);
  Bind(next?new FacePose(next,data):null,next);
 }
 public void Restore(){
  if(mask!=0&&skin&&skin.sharedMesh==mesh)
   for(int i=0;i<ids.Length;i++)if((mask&(1<<i))!=0&&Mathf.Abs(skin.GetBlendShapeWeight(ids[i])-written[i])<.001f)
    skin.SetBlendShapeWeight(ids[i],before[i]);
  mask=0;
 }
 public void Reset(){Restore();Array.Clear(current,0,current.Length);}
 void Add(int slot,float value,int alt,float fraction){
  if(ids[slot]>=0)target[slot]+=value;
  else if(ids[alt]>=0)target[alt]+=value*fraction;
  else if(ids[0]>=0)target[0]+=value*.55f;
 }
 public void Apply(SpeechSpectrum.Vowels v,float dt,float strength){
  Refresh();
  Restore();
  if(!available||!skin||skin.sharedMesh!=mesh)return;
  Array.Clear(target,0,target.Length);
  var t=v.Scale(Mathf.Clamp01(strength)*Mathf.Min(.86f,.86f/Mathf.Max(.001f,v.Sum)));
  Add(0,t.a,4,.8f);Add(1,t.i,0,.32f);Add(2,t.u,4,.76f);
  Add(3,t.e,1,.72f);Add(4,t.o,2,.76f);
  // Some rigs only widen or purse the lips on I/U. Transfer part of each
  // vowel to jaw opening, preserving the total blend and manual headroom.
  if(ids[0]>=0){
   for(int i=1;i<5;i++){
    float share=target[i]*(i==1?.22f:i==2?.28f:.34f);
    target[i]-=share;target[0]+=share;
   }
  }
  if(ids[1]<0||ids[3]<0)target[5]=.26f*(t.i+t.e);
  if(ids[2]<0||ids[4]<0)target[6]=.28f*(t.o+t.u);
  float sum=0;
  for(int i=0;i<ids.Length;i++){
   if(ids[i]<0)continue;
   float k=1-Mathf.Exp(-Mathf.Clamp(dt,0,.2f)/(target[i]>current[i]?.032f:.054f));
   current[i]=Mathf.Lerp(current[i],target[i],k);
   if(current[i]<.001f)current[i]=0;
   before[i]=skin.GetBlendShapeWeight(ids[i]);
   if(i<5)sum+=Mathf.Max(0,before[i]);
  }
  float limit=Mathf.Clamp01(1-sum/100);
  float amount=current[0]+current[1]+current[2]+current[3]+current[4];
  limit*=Mathf.Min(1,.86f/Mathf.Max(.001f,amount));
  for(int i=0;i<ids.Length;i++){
   if(ids[i]<0||current[i]<=0||limit<=0||before[i]>=100)continue;
   written[i]=Mathf.Min(100,before[i]+100*current[i]*limit);
   skin.SetBlendShapeWeight(ids[i],written[i]);mask|=1<<i;
  }
 }
}
}
