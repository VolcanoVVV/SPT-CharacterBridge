#ifdef CB_STUDIO_SCENE
 #include "Environment.cginc"
 #if defined(CB_EF_STYLE) || defined(CB_GI_PAINT) || defined(CB_GENERATION_TWO)
  #include "LightRig.cginc"
 #endif
#endif
#include "WaveTone.cginc"
#include "Decode.cginc"
#ifdef CB_GENERATION_TWO
 #include "Gen2/Face.cginc"
#endif
#include "Lighting.cginc"
#include "Finish.cginc"
#ifdef CB_EF_STYLE
 #include "Assets/WaveFace.cginc"
 #include "Endfield.cginc"
#endif
#ifdef CB_DIRECTED_PAINT
 #include "Assets/WaveFace.cginc"
 #ifdef CB_GI_PAINT
  #include "Genshin.cginc"
 #endif
 #ifdef CB_NTE_PAINT
  #include "DirectedPaint.cginc"
 #endif
#endif
#ifdef CB_GENERATION_TWO
 #include "Gen2/Dispatch.cginc"
#endif
half3 CBBaseLook(VOut i,out half3 n,out float tone){
 CBStudioData s=CBDecodeStudio(i.uv.xy);
 half2 xy=(tex2D(_NormalXY,i.uv.xy).rg-.5)*half2(2,2*_CBMapOptions.w);
 float relief=_Strength;
 #ifdef CB_EF_STYLE
 relief*=lerp(1,_EFPbr.w,_EFGrade.x);
 #endif
 n=CBToneUnit(i.smoothN+(xy.x*i.t+xy.y*i.b)*relief*lerp(.38,.045,_CBPart.x)+half3(0,.00001,0));
 half3 view=normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
 half3 key=normalize(half3(-.42,.74,.56));
 #ifdef CB_STUDIO_SCENE
 #ifdef CB_EF_STYLE
 // Preview views can face either direction in the world. Match the camera-fixed
 // portrait key when there is no scene payload. In a raid keep the world frame.
 if(_CBEnvSky.w<=0 && _EFGrade.x>0){
  float3 studio=mul(float3(.42,.74,.56),(float3x3)UNITY_MATRIX_V);
  if(_CBRigAxis.w>.5 && dot(_CBRigAxis.xyz,_CBRigAxis.xyz)>.001)
   studio=_CBRigAxis.xyz;
  key=CBToneUnit(lerp(key,CBToneUnit(studio),saturate(_EFGrade.x)));
 }
 #endif
 #ifdef CB_GI_PAINT
 if(_CBEnvSky.w<=0 && abs(_CBPaintMode.x-1)<.5){
  float3 studio=mul(float3(-.39,.53,.76),(float3x3)UNITY_MATRIX_V);
  if(_CBRigAxis.w>.5 && dot(_CBRigAxis.xyz,_CBRigAxis.xyz)>.001)studio=_CBRigAxis.xyz;
  key=CBToneUnit(studio);
 }
 #endif
 #ifdef CB_GENERATION_TWO
 if(_CBEnvSky.w<=0){
  float3 studio=mul(float3(-.39,.53,.76),(float3x3)UNITY_MATRIX_V);
  if(_CBRigAxis.w>.5 && dot(_CBRigAxis.xyz,_CBRigAxis.xyz)>.001)studio=_CBRigAxis.xyz;
  key=CBToneUnit(studio);
 }
 #endif
 if(_CBEnvSky.w>0){
  float power=saturate(_CBEnvSun.w*.81)*_CBEnvSky.w;
  float3 sun=lerp(key,_CBEnvDirection.xyz,power);
  if(dot(sun,sun)>.01)key=normalize(sun);
  key=CBLocalKey(key,i.wp,.86);
 }
 #endif
 half edge=abs(dot(normalize(i.normal),view));
 half contour=1-smoothstep(.02,clamp(fwidth(edge)*1.2,.085,.28),edge);
 half lines=(1-s.ink*.34*_ToneInk)*(1-contour*_ToneEdge*lerp(.49,.10,_CBPart.x));
 #if defined(CB_GENERATION_TWO) && !defined(CB_EF_STYLE)
 return CB2Paint(s,i,n,view,key,lines,tone);
 #elif defined(CB_GI_PAINT) && !defined(CB_NTE_PAINT)
 // Published GI materials have a fixed technique. Skip the generic lighting pass.
 return CBGenshinPaint(s,i.uv.xy,n,view,key,i.b,lines,tone);
 #else
 half3 c=CBStudioLight(s,n,key,tone);
 c=CBStudioFinish(c,s,n,view,key,i.t);
 #ifdef CB_EF_STYLE
 float3 beforeGrade=c;
 #endif
 tone*=lines;
 half lum=dot(c,half3(.2126,.7152,.0722));
 c=lerp(lum.xxx,c,_CBChroma.x);
 c=(c-.5)*_CBChroma.y+.5;
 // A gentle shoulder keeps bright lace and hair below clipping in the portrait pass.
 c=max(0,c*_CBChroma.z*lines)*.944;
 half3 highlights=max(0,c-.72);
 c=min(c,.72)+highlights/(1+highlights*3.65);
 // Separate paint response from emissive and subsequent local scene illumination.
 UNITY_BRANCH if(_CBWaveTone.x>0){
  float3 pigment=c;
  c=CBWaveGrade(c,n,key,_CBPart,_CBPaintMode.y,0);
  // Protect skin and hair under cool fill before adding emission.
  float weight=saturate(_CBPart.y+_CBPart.w)*saturate(_CBWaveTone.x)*saturate(_CBWaveTone.y);
  c=CBWaveBounce(c,pigment,float3(.91,.90,.96)*clamp(_CBWaveTone.z,.55,1.35),weight*.76);
 }
 float3 stock=saturate(c+s.emission*_CBChroma.w);
 #ifdef CB_EF_STYLE
 UNITY_BRANCH if(_EFGrade.x>0 && _EFRegion.x>.5){
  EF12Input a;
  a.base=s.albedo;a.shaded=beforeGrade;
  a.n=n;a.view=view;a.light=key;a.uv=i.uv.xy;a.emission=s.emission;
  a.strand=i.b+i.t*xy.x*.26;a.normalRG=xy;a.packed=s.field;
  float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
  float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
  a.headLight=float2(dot(key,right),dot(key,cross(right,up)));
  #ifdef CB_GENERATION_TWO
   if(_EFRegion.x==1 && _CBWaveAnchor.w>.0001){
    float2 rel=(i.rest.xy-_CBWaveAnchor.xy)/_CBWaveAnchor.w;
    float3 roundN=CBToneUnit(cross(right,up)+right*rel.x*.38+up*(rel.y+.19)*.23);
    a.n=CBToneUnit(lerp(roundN,n,.14));
    n=a.n;
   }
  #endif
  a.surface=float3(s.metal,s.roughness,s.ao);a.inkVisibility=lines;
  a.scene=0;a.daylight=0;a.sky=0;a.rigLift=0;
  #ifdef CB_STUDIO_SCENE
   a.rigLift=min(.28,max(0,_CBRigCurve.x-1))*saturate(_CBRigAxis.w);
   a.scene=saturate(_CBEnvSky.w);
   a.daylight=saturate(.81*_CBEnvSun.w);
   a.sky=saturate(EF12Y(_CBEnvSky.rgb));
  #endif
  float3 ef=EF12Paint(a);
  #ifdef CB_GENERATION_TWO
   ef=CB2Endfield(a,ef);
  #endif
  stock=lerp(stock,ef,saturate(_EFGrade.x));
 }
 #endif
 #ifdef CB_GI_PAINT
 UNITY_BRANCH if(abs(_CBPaintMode.x-1)<.5)
  stock=CBGenshinPaint(s,i.uv.xy,n,view,key,i.b,lines,tone);
 #endif
 #ifdef CB_NTE_PAINT
 UNITY_BRANCH if(_CBPaintMode.x>1.5)
  stock=CBDirectedPaint(s,i.uv.xy,n,view,key,i.b,lines,tone);
 #endif
 return stock;
 #endif
}
