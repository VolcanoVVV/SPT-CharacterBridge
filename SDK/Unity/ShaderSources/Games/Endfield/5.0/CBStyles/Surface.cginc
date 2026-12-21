// Endfield 5.0 / ABI 4.3. Compatibility headers supply binding, eyes,
// fibre shell and transmission helpers. Only this entry evaluates dry colour.
#ifdef CB_STUDIO_SCENE
 #include "Environment.cginc"
 #include "LightRig.cginc"
#endif
#include "Gen2/EF25.cginc"
#include "WaveTone.cginc"
#include "Decode.cginc"
#ifdef CB_MATERIAL_RAIN
 #define CB_RAIN_DECODED 1
 static float3 cbRainSurface=float3(0,.75,.5);
#endif
#include "Gen2/Face.cginc"
#include "Assets/WaveFace.cginc"
#include "Endfield.cginc"
#include "Gen2/Dispatch.cginc"
#include "Gen2/EF27.cginc"
#include "Gen2/EF28Skin.cginc"
#include "Gen2/EF30.cginc"
#include "Gen2/EF26.cginc"
#include "Gen2/EF41.cginc"
#include "Gen2/EF50Light.cginc"
#include "Gen2/EF50Skin.cginc"
#include "Gen2/EF50Hair.cginc"
#include "Gen2/EF50Surface.cginc"

half3 CBBaseLook(VOut i,out half3 normal,out float tone,float selfVis){
 CBStudioData s=CBDecodeStudio(i.uv.xy);
 #ifdef CB_MATERIAL_RAIN
 cbRainSurface=float3(s.metal,s.roughness,E25Y(s.albedo));
 #endif
 float4 raw=tex2D(_NormalXY,i.uv.xy);
 float2 signs=float2(1,_CBMapOptions.w);
 float2 xy=(raw.rg*2-1)*signs;
 float3 geo=E25U(i.smoothN);
 float3 n=EF50Normal(geo,i.t,i.b,xy,_Strength*lerp(.39,.07,_CBPart.x));
 float3 v=E25U(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
 EFKey k=EFKeyAt(i.wp);
 float kind=_EFRegion.x;
 float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 EF12Input a=(EF12Input)0;
 a.n=n;a.light=k.dir;a.view=v;a.uv=i.uv.xy;a.base=s.albedo;
 a.surface=float3(s.metal,s.roughness,s.ao);a.packed=s.field;
 a.headLight=float2(dot(k.dir,right),dot(k.dir,cross(right,up)));
 a.strand=i.b+i.t*xy.x*.26;a.normalRG=xy;a.bindPos=i.rest.xyz;a.contact=i.pm;
 a.beam=k.beam;a.daylight=k.daylight;
 tone=saturate(.56+.44*dot(n,k.dir));
 float vis=saturate(selfVis)*lerp(.62,1,s.ao);
 // The shade texture owns the shared sampler. Keep its authored shadow
 // colour in the response even when the corresponding weight is zero.
 float3 plain=lerp(s.shade,s.albedo,tone);
 float3 c=plain;
 if(kind==1||kind==2){
  c=EF50Skin(a,k,vis,n);
  // Contact and fringe shadows depend on the baked head frame.
  c=E27Skin(a,c,i.pm);
  if(kind==1)c=lerp(c,E30Face(a,c),lerp(1,.54,_EF50Input.y));
 }
 else if(kind==3){
  float3 specN=n;
  if(_EF50Input.x>.5)specN=EF50Normal(geo,i.t,i.b,(raw.ba*2-1)*signs,_Strength);
  c=EF50Hair(a,k,specN,i.t,i.b,vis);
  if(_EF41Source.w>.5&&_EF25Anchor.w>.001){
   // The broad return follows the skull. Only the fine lobe follows BA.
   float3 crown=E41Hair(a,c,i.shelter.zw,E41Near(i.wp));
   c=lerp(c,crown,saturate(_EF50Mix.y));
  }
 }else if(kind==6||kind==7||kind==8)c=EF50Material(a,k,vis,kind);
 else if(kind==4||kind==5||kind==9)c=s.albedo;
 float weight=saturate(_EFGrade.x*_EF25Tune.x)*(1-_EF50Flags.w);
 float edge=abs(dot(E25U(i.normal),v));
 float ink=(1-s.ink*.34*_ToneInk)*(1-.30*_ToneEdge*(1-smoothstep(.015,.16,edge)));
 float3 tint=clamp((.08+s.shade)/(.08+s.albedo),.64,1.10);
 c*=lerp(1,tint,.18*(1-tone));
 float3 lit=E30Bounce(c,n,a.base,i.pm.x)*k.tint*k.strength*exp2(_EFGrade.y)*ink;
 lit=lerp(E25Y(lit).xxx,lit,_EFGrade.w);
 normal=n;
 return EF50Finish(lerp(plain,lit,weight)+s.emission*_EFPbr.z);
}
