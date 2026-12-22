// Called from both host paths before rain / equipment / observation effects.
#define CB_ZENLESS_STYLE 1
#include "CBStyles/Zenless.cginc"
#include "Zenless30.cginc"
float4 _CBPlay,_CBPulse,_CBLight,_CBGloss;
#ifdef CB_PAINT_CAPTURE
#define CB_CAPTURE_KEY 1
float3 _CBSelfLight;
#endif
#include "Shared/FaceLightV1.cginc"
#include "Zenless40.cginc"
float3 PmxFinish(VOut i,float3 c,float3 N){
 float3 base=c*_CBTint.rgb;
 if(!Z40Receiver() && _CBPlay.y<=0 && _CBPulse.w<=0 && !any(_CBGloss))return base;
 float3 V=Z30Safe(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
 N=Z30Safe(N);
 float3 L=Z30Safe(float3(-.32,.72,.68));
 if(dot(_WorldSpaceLightPos0.xyz,_WorldSpaceLightPos0.xyz)>.001)
  L=Z30Safe(_WorldSpaceLightPos0.xyz-i.wp*_WorldSpaceLightPos0.w);
 #ifdef CB_PAINT_CAPTURE
  if(dot(_CBSelfLight,_CBSelfLight)>.001)L=Z30Safe(_CBSelfLight);
 #endif
 float nh=saturate(dot(N,Z30Safe(V+L)));
 float2 uv=i.uv.xy;
 float strength=saturate(_CBPlay.y);
 int kind=(int)_CBPlay.x;
 float3 result=base;
 if(Z40Receiver()){
   float3 dye=toPaint(tex2D(_MainTex,uv).rgb*_Color.rgb)*_CBTint.rgb;
   float3 key=CBFaceDirection(L);
   result=Z40EyeSlot()?Z30Eye(i,dye,base,N,key,V):Z40Skin(i,dye*_CBZenResponse.x,key);
 }else if(_CBZenEye>.5){
   float3 src=toPaint(tex2D(_MainTex,uv).rgb*_Color.rgb)*_CBTint.rgb;
   result=lerp(base,Z30Eye(i,src,base,N,L,V),strength);
 }else if(kind>0)result=lerp(base,Z30Paint(i,base,N,V,L,kind),strength);
 result+=_CBGloss.rgb*(.12+.4*pow(nh,28));
 if(_CBPulse.w>0){
  float t=_CBPulse.x;
  float2 p=i.rest.xy;
  float bend=sin(32*p.x+6*p.y-t*1.4)+.22*sin(54*p.x+t);
  float phase=dot(p,float2(-2.1,3.2))+t*.23+_CBPulse.y*bend;
  float crest=pow(.5+.5*cos(6.2831853*phase),3);
  float2 field=uv*85+float2(0,t*.49);
  float seed=frac(sin(dot(floor(field),float2(17.12,97.13)))*17437.13);
  float2 q=frac(field)-.5;
  float sparkle=exp2(-84*dot(q,q))*step(.89,seed)*(.5+.5*sin(t*4+seed*86))*saturate(1-fwidth(uv.x)*120);
  result+=_CBLight.rgb*_CBPulse.w*(.25*crest+_CBPulse.z*sparkle);
 }
 if(!Z40Receiver()&&abs(_CBPlay.z)>.001)result+=.055*sin(42*i.rest.y-_CBPlay.w*_CBPlay.z)*strength;
 return Z30Display(saturate(result));
}
