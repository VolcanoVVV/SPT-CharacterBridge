#include "MmdSurface.cginc"
// Optional eye window in rest space. All dimensions in mesh units.
// x = eye offset from centre, y = eye level, z = rear cutoff, w = vertical radius.
float4 _CBEyeWindow, _CBVeilUV, _CBStyleSwitch;
#include "Assets/FeatureMask.cginc"
// Negative w marks an eye-relative forward plane for a shared hair mesh.
float4 _CBFeatureOptions;
bool CBBehindFringe(VOut i){
 return _CBFeatureRole>5.5&&_CBFeatureOptions.w<-.5&&i.rest.z<_CBFeatureOptions.z;
}
void CBFeatureClip(VOut i,half alpha){
 if(CBBehindFringe(i))discard;
 if(_CBMmd.x==2)CBMmdClip(i.uv.xy);
 else if(_CBMmd.x==0)clip(alpha-.32);
}
float _CBVeilCamera;
float CBTransparency(VOut i){
 float4 e=_CBEyeWindow;
 float a=0;
 UNITY_BRANCH if(e.w>0){
  float3 p=i.rest.xyz;
  float2 d=float2((abs(p.x)-e.x)/(e.w*1.88),(p.y-e.y)/e.w);
  float mask=(1-smoothstep(.42,1.17,length(d)))*smoothstep(e.z,e.z+e.w*.58,p.z);
  a=mask*lerp(.72,_CBStyleSwitch.y,_CBStyleSwitch.x);
 }
 UNITY_BRANCH if(_CBVeilUV.z>_CBVeilUV.x&&all(i.uv.xy>=_CBVeilUV.xy)&&all(i.uv.xy<=_CBVeilUV.zw)){
  float2 u=i.uv.xy*float2(1780,1320);
  float2 weave=.5+.5*cos(u*6.283185);
  float nearView=1-smoothstep(.28,.86,max(fwidth(u.x),fwidth(u.y)));
  float gap=i.uv.x-_CBVeilUV.x;
  a=(.36+.115*nearView*(weave.x+weave.y-1))*lerp(.14,1,smoothstep(.005,.0075,gap))*lerp(1,.18,smoothstep(.025,.066,gap));
  half3 view=normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
  half rim=1-saturate(abs(dot(normalize(i.normal),view)));
  a=1-CBMmdSheer(1-a,rim);
 }
 return saturate(a);
}
// Keep native depth if another nearby actor requests the late pass but
// this one is distant. Use the same projected distance as CharacterDetail.
bool CBFeatureLate(VOut i){
 #ifdef CB_EF43
 // Rear roots stay in the original opaque pass. A tip may enter the late
 // pass only with a matching colour/depth pair on a marked hair material.
 if(CBBehindFringe(i)&&E43OpacityLoss(i.pm.y,i.pm.w)<.002)return false;
 #else
 if(CBBehindFringe(i))return false;
 #endif
 float zoom=min(1.0,1.732051/max(.01,abs(UNITY_MATRIX_P._m11)));
 float3 delta=(_WorldSpaceCameraPos.xyz-i.wp)*zoom;
 return unity_OrthoParams.w>.5 || dot(delta,delta)<900;
}
void CBVeilDepth(VOut i){
 // Only a v2 camera can restore full fringe depth and colour later.
 if(_CBFeatureRole>5.5){
  if(_CBVeilCamera>1.5&&CBFeatureLate(i))discard;
  return;
 }
 float f=CBTransparency(i);
 if(f<.00401)return;
 // Without a portrait camera use spatial coverage to retain the native depth path.
 if(_CBVeilCamera>.5)discard;
 float threshold=frac(52.9829189*frac(dot(floor(i.pos.xy),float2(.06711056,.00583715))));
 clip(threshold-f);
}
