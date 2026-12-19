// Compiled once per game for both vertex-compatible API 2 surfaces.
// The actor's captured shadow field remains the only shadow source.
#ifdef CB_WAVE25
 #include "Wave25.cginc"
#endif
#include "Assets/WaveFace.cginc"
#include "Common.cginc"
#if defined(CB_GAME_Genshin)
 #include "Genshin.cginc"
#elif defined(CB_GAME_Honkai3)
 #include "Honkai3.cginc"
#elif defined(CB_GAME_StarRail)
 #include "StarRail.cginc"
#elif defined(CB_GAME_UmaMusume)
 #include "UmaMusume.cginc"
#elif defined(CB_GAME_Gakumas)
 #include "Gakumas.cginc"
#elif defined(CB_GAME_Zenless)
 #include "Zenless.cginc"
#elif defined(CB_GAME_Promilia)
 #include "Promilia.cginc"
#elif defined(CB_GAME_WutheringWaves)
 #include "WutheringWaves.cginc"
#elif defined(CB_GAME_Endfield)
 #include "Endfield.cginc"
#elif defined(CB_GAME_GirlsFrontline2)
 #include "GirlsFrontline2.cginc"
#elif defined(CB_GAME_Neverness)
 #include "Neverness.cginc"
#elif defined(CB_GAME_Punishing)
 #include "Punishing.cginc"
#elif defined(CB_GAME_Snowbreak)
 #include "Snowbreak.cginc"
#elif defined(CB_GAME_InfinityNikki)
 #include "InfinityNikki.cginc"
#elif defined(CB_GAME_LoveDeepspace)
 #include "LoveDeepspace.cginc"
#else
 #error Unknown character shading module
#endif
float CB2Contact(float occ,VOut i){
 float keep=lerp(CB2_FACE_CONTACT,.10,_CBPaintMode.y);
 float gain=lerp(lerp(1,.76,_CBPart.y),keep,_CBPart.x);
 // WaveFace already limits real contact to the forehead.
 gain=lerp(gain,.88,step(.5,_CBWaveShape.x));
 // Use the pose-independent eye line for contact from the bangs. Keep real
 // directional light on the lower face, including while the character nods.
 if(_CBPart.x>.5 && _CBWaveShape.x<.5 && _CBWaveAnchor.w>.0001){
  float h=(i.rest.y-_CBWaveAnchor.y)/_CBWaveAnchor.w;
  gain*=lerp(.15,1,smoothstep(-.36,.48,h));
 }
 return saturate(occ)*gain;
}
#ifndef CB_GAME_Endfield
half3 CB2Paint(CBStudioData s,VOut i,float3 n,float3 v,float3 l,float lines,out float tone){
 CB2Pixel p;
 #ifdef CB_WAVE25
 l=CB25Dir(l);
 #endif
 p.n=n;p.v=v;p.l=l;p.uv=i.uv.xy;p.strand=CBToneUnit(i.b);
 p.nl=dot(n,l);p.nv=saturate(abs(dot(n,v)));
 p.h=CBToneUnit(v+l);p.nh=saturate(dot(n,p.h));
 p.skin=_CBPart.w;p.eye=_CBPaintMode.y;p.face=_CBPart.x*(1-p.eye);
 p.hair=_CBPart.y;p.metal=s.metal;p.lines=lines;
 p.day=1;
 #ifdef CB_STUDIO_SCENE
 if(_CBEnvSky.w>0)p.day=smoothstep(.05,.66,_CBEnvSun.w*.81+dot(_CBEnvSky.rgb,float3(.23,.68,.09)));
 #endif
 #ifdef CB_WAVE25
 if(_CB25Layout.x>.5)p.day=CB25Day();
 #endif
 #if defined(CB_GAME_StarRail)
 return CB2Game(s,p,i.rest.xyz,i.wp,tone);
 #elif defined(CB_GAME_Honkai3)
 return CB2Game(s,p,i.rest.xyz,tone);
 #else
 return CB2Game(s,p,tone);
 #endif
}
#endif
