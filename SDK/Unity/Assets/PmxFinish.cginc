#ifdef CB_ZENLESS_STYLE
 #include "Assets/CBStyles/Zenless.cginc"
#endif
// PMX finishing in paint space. UV8 carries visibility, chord (metres),
// normal variation and the authored or geometric face threshold.
float4 _CBPlay,_CBPulse,_CBLight,_CBGloss;
#ifdef CB_PAINT_CAPTURE
#define CB_CAPTURE_KEY 1
float3 _CBSelfLight;
#endif
float3 PmxFinish(VOut i,float3 c,float3 N){
 float3 base=c*_CBTint.rgb;
 if(_CBPlay.y<=0 && _CBPulse.w<=0 && !any(_CBGloss))return base;
 float3 V=normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
 N=normalize(N+1.e-6);
 float3 L=normalize(float3(-.32,.72,.68));
 if(dot(_WorldSpaceLightPos0.xyz,_WorldSpaceLightPos0.xyz)>.001)
  L=normalize(_WorldSpaceLightPos0.xyz-i.wp*_WorldSpaceLightPos0.w);
 #ifdef CB_ZENLESS_STYLE
  #ifdef CB_PAINT_CAPTURE
   if(dot(_CBSelfLight,_CBSelfLight)>.001)L=normalize(_CBSelfLight);
  #endif
  float nh=saturate(dot(N,normalize(V+L+1e-6)));
  float2 uv=i.uv.xy;
  float strength=saturate(_CBPlay.y);
  int kind=(int)_CBPlay.x;
  float3 result=base;
  if(_CBZenEye>.5){
   float3 src=toPaint(tex2D(_MainTex,uv).rgb*_Color.rgb)*_CBTint.rgb;
   result=lerp(base,CBZenEyeColor(src,base),strength);
  }
  else if(kind>0)result=lerp(base,CBZenless(i,base,N,V,L,kind),strength);
 #else
 #ifdef CB_PAINT_CAPTURE
  #if defined(CB_STUDIO_RENDER)
   if(_CBWaveTone.x>0 && _CBPlay.x==4 && dot(_CBSelfLight,_CBSelfLight)>.001)L=normalize(_CBSelfLight);
  #elif defined(CB_WAVE_PRIVATE)
   if(_CBPlay.x==4 && dot(_CBSelfLight,_CBSelfLight)>.001)L=normalize(_CBSelfLight);
  #endif
 #endif
 float3 H=normalize(V+L+1e-6);
 float fresnel=pow(1-saturate(abs(dot(V,N))),3);
 float nh=saturate(dot(N,H));
 float3 result=base;
 int kind=(int)_CBPlay.x;
 float strength=_CBPlay.y;
 float2 uv=i.uv.xy;
 float thin=1-smoothstep(.001,.04,i.pm.y);
 float ao=lerp(.81,1.,i.pm.x);
 #if defined(CB_EF26)
 // The game shader owns the key. Preserve PMX AO, material morphs and animated FX.
 if(_EF25Layout.x>0 && _EF25Layout.y!=9){
  result=base;
  ao=lerp(1,ao,kind==1?.3:.82);
 }else
 #endif
 #if defined(CB_GAME_StarRail)
 // The game module has already evaluated the head-space terminator. The
 // generic PMX pass uses a separate world key and a normal-derived threshold.
 // Keep its AO control, tint, animated gloss, flow and pulse, but no second key.
 if(kind==1 || kind==2 || kind==4){
  result=base;
  ao=lerp(1.,ao,kind==1?.32:.64);
 }else
 #endif
 if(kind==1){
  if(_CBWaveShape.x>.5)return base;
  float side=dot(L,normalize(i.t+1e-6));
  float a=saturate(.5-.5*side);
  float key=smoothstep(a-.065,a+.065,i.pm.w);
  result=base*lerp(float3(.87,.77,.82),float3(1.05,1.01,1.),key);
  result+=float3(.065,.027,.021)*thin*saturate(-dot(L,N));
 }else if(kind==2){
  float3 strand=normalize(i.b+.1*i.t+1e-6);
  float shift=dot(strand,H);
  float fine=sin(uv.x*930+sin(uv.y*21)*3)*saturate(1-fwidth(uv.x)*390);
  float band=exp2(-110*pow(abs(shift-.095+.018*fine),2));
  float fill=exp2(-19*pow(abs(shift+.24),2));
  result=base*(.94+.025*fine)+(.21*band+.075*fill)*float3(1,.86,.81)+.13*fresnel;
 }else if(kind==3){
  float2 parallax=float2(dot(V,i.t),dot(V,i.b))*.006;
  float3 iris=toPaint(tex2D(_MainTex,uv-parallax).rgb);
  result=lerp(base,iris*_CBTint.rgb,.32)+float3(.85,.95,1)*(.65*pow(nh,125)+.15*fresnel);
 }else if(kind==4){
  float wrap=saturate((dot(N,L)+.42)/1.42);
  result=base*lerp(float3(.86,.74,.73),float3(1.04,1.01,1),wrap)
    +float3(.24,.072,.04)*thin*max(0,-dot(L,N))+.04*pow(nh,18);
 }else if(kind==5||kind==7){
  float2 thread=uv*float2(1320,1980);
  float weave=sin(thread.x)*sin(thread.y)*saturate(1-max(fwidth(thread.x),fwidth(thread.y))*.4);
  float fibre=exp2(-23*pow(abs(dot(normalize(i.t+1e-6),H)),2));
  result=base*(1+.052*weave)+.043*fibre+.055*fresnel;
  if(kind==5)result=result*lerp(1.09,.52,sqrt(fresnel))+.09*pow(nh,24);
 }else if(kind==6){
  float3 R=reflect(-V,N);
  float3 env=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,R,2),unity_SpecCube0_HDR);
  result=base*(.84+.42*env)+.34*pow(nh,60)+.24*fresnel;
 }
 result=lerp(base,result*ao,strength);
 #endif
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
 if(abs(_CBPlay.z)>.001)result+=.055*sin(42*i.rest.y-_CBPlay.w*_CBPlay.z)*strength;
 return saturate(result);
}
