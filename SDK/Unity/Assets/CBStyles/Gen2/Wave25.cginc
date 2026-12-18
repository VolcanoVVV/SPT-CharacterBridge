#ifndef CB_WAVE25_INCLUDED
#define CB_WAVE25_INCLUDED
float4 _CB25Layout,_CB25Mix,_CB25Art;
UNITY_DECLARE_TEX2D_NOSAMPLER(_CB25Control);
UNITY_DECLARE_TEX2D_NOSAMPLER(_CB25Shadow);
UNITY_DECLARE_TEX2D_NOSAMPLER(_CB25Ramp);
UNITY_DECLARE_TEX2D_NOSAMPLER(_CB25LUT);
#ifdef CB_STUDIO_SCENE
 #include "Assets/CBStyles/LightRig.cginc"
 #include "Assets/CBStyles/SceneResponse.cginc"
#endif
// All energies below drive colour selection only. Exposure belongs to the bridge.
bool CB25Scene(){
 #if defined(CB_STUDIO_SCENE)
 return _CB25Layout.x>.5 && _CBRigAxis.w<.5 && _CBSceneState.x>0;
 #else
 return false;
 #endif
}
float CB25Day(){
 #ifdef CB_STUDIO_SCENE
 if(_CBRigAxis.w>.5)return 1;
 if(CB25Scene())return saturate(_CBSceneState.y);
 if(_CBEnvSky.w>0)return smoothstep(.05,.66,_CBEnvSun.w*.81+dot(_CBEnvSky.rgb,float3(.23,.68,.09)));
 #endif
 return 1;
}
float3 CB25Dir(float3 fallback){
 #ifdef CB_STUDIO_SCENE
 if(_CB25Layout.x>.5){
  if(_CBRigAxis.w>.5 && dot(_CBRigAxis.xyz,_CBRigAxis.xyz)>.0001)return normalize(_CBRigAxis.xyz);
  if(CB25Scene() && dot(_CBSceneAxis.xyz,_CBSceneAxis.xyz)>.0001)return normalize(_CBSceneAxis.xyz);
 }
 #endif
 return fallback;
}
float3 CB25SunColor(){
 #ifdef CB_STUDIO_SCENE
 if(CB25Scene())return _CBSceneSun.rgb;
 if(_CBEnvSky.w>0)return _CBEnvSun.rgb;
 #endif
 return 1;
}
// Linear data. R root-to-tip, G cavity visibility, B highlight, A edge response.
float4 CB25Data(float2 uv){
 float4 m=float4(.5,1,1,1);
 UNITY_BRANCH if(_CB25Layout.z>.5)m=UNITY_SAMPLE_TEX2D_SAMPLER(_CB25Control,_Shade,uv);
 return lerp(float4(.5,1,1,1),m,saturate(_CB25Art.w));
}
// Two layers of five material rows. Bilinear lookup across the band only.
float3 CB25Bands(float3 c,float light,float day,float4 control){
 UNITY_BRANCH if(_CB25Layout.w>.5 && (_CB25Mix.x*_CB25Art.w)>.0001){
  float2 q=float2((.5+255*saturate(light))/256,(_CB25Layout.w-.5)/10);
  float3 low=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_CB25Ramp,_Shade,q,0).rgb;
  float3 high=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_CB25Ramp,_Shade,q+float2(0,.5),0).rgb;
  float3 tint=lerp(low,high,day)*2;
  c*=lerp(1,tint,saturate((_CB25Mix.x*_CB25Art.w)));
 }
 float ramp=(control.x-.5)*_CB25Art.x*_CB25Art.w;
 c*=1+ramp*lerp(float3(.086,.092,.124),float3(.132,.078,.042),day);
 return c;
}
// RGB16 strip in display space. Sample texel centres; no mip or wrap at slice boundaries.
float3 CB25Grade(float3 c,float gain){
 UNITY_BRANCH if(_CB25Layout.x>.5 && _CB25Layout.w>.5){
  float3 rgb=c*gain;
  float y=dot(rgb,float3(.24,.67,.09));
  float day=CB25Day();
  float weight=1;
  #ifdef CB_STUDIO_SCENE
  if(_CBRigAxis.w<.5)weight=.32+.68*day;
  #endif
  float3 fill=lerp(float3(.78,.85,1.1),float3(1,.965,.91),day);
  rgb+=max(0,1-rgb)*smoothstep(.09,.65,y)*.092*_CB25Art.y*_CB25Art.w*weight*fill;
  UNITY_BRANCH if((_CB25Mix.y*_CB25Art.w)>0){
   float3 t=saturate(rgb)*15;
   float b=floor(t.z);
   float2 q=(float2(16*b+t.x,t.y)+.5)/float2(256,16);
   float3 left=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_CB25LUT,_Shade,q,0).rgb;
   float3 right=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_CB25LUT,_Shade,q+float2(min(1,15-b)/16,0),0).rgb;
   float influence=saturate((_CB25Mix.y*_CB25Art.w))*(.56+.44*weight);
   rgb+=influence*(lerp(left,right,frac(t.z))-saturate(rgb));
  }
  c=rgb/max(gain,.001);
 }
 return c;
}
// R/G left/right key, B front key, A close-range contact on the receiving surface.
// Crossfade against the live depth map so moving fringe never stamps two full shadows.
float CB25Fringe(float occ,float2 uv,float side,float front,float up,float y,float aa){
 float result=occ;
 UNITY_BRANCH if(_CB25Layout.y>1.5 && (_CB25Mix.z*_CB25Art.w)+(_CB25Mix.w*_CB25Art.w)>0){
  float4 vis=UNITY_SAMPLE_TEX2D_SAMPLER(_CB25Shadow,_Shade,uv);
  float shadow=lerp(vis.b,lerp(vis.r,vis.g,step(0,side)),smoothstep(.02,.86,abs(side)));
  float visKey=smoothstep(-.22,.42,front)*smoothstep(-.22,.45,up);
  float envelope=smoothstep(-.15,.49,y)*(1-smoothstep(.088,.25,aa));
  float contact=vis.a*saturate((_CB25Mix.z*_CB25Art.w))*.21;
  float fringe=shadow*visKey*saturate((_CB25Mix.w*_CB25Art.w))*.34;
  float primary=max(occ,envelope*fringe*(.48+.52*saturate(occ*5)));
  // Contact occupies only the remaining headroom, even if cast shade dominates.
  result=primary+contact*envelope*(1-saturate(primary*2.65));
 }
 return result;
}
#endif
