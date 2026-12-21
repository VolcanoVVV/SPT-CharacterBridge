// Character-local display lighting. Sky.w is reset by the capture after every group.
#ifndef CB_SCENE_LIGHT
#define CB_SCENE_LIGHT
#include "LocalKey.cginc"
float CBFootShade(float3 p,float4 foot){
 float3 delta=(p-foot.xyz)*float3(4.8,9.2,4.8);
 return foot.w*exp2(-dot(delta,delta));
}
float3 CBReceiveEnvironment(float3 c,float3 wp,float3 normal,float3 view,float protect,float preserveFill){
 float3 result=c;
 UNITY_BRANCH if(_CBEnvSky.w>0){
 float3 n=normalize(normal+float3(0,.00001,0));
 float3 amb=lerp(_CBEnvFloor.rgb,_CBEnvSky.rgb,saturate(.53+.43*n.y));
 float energy=dot(amb,float3(.24,.67,.09));
 float key=saturate(dot(n,_CBEnvDirection.xyz)*.46+.54);
 float sunny=saturate(_CBEnvSun.w*.81);
 float light=saturate(energy*1.38+(.30+.61*key)*sunny);
 float3 shift=(amb-energy)*.55+(_CBEnvSun.rgb-1)*(.35*key*sunny);
 float3 paint=c*(lerp(.677,1.04,light)+shift);
 float edge=pow(1-saturate(abs(dot(view,n))),3);
 paint+=edge*(.065*amb+.094*key*sunny*_CBEnvSun.rgb);
 UNITY_BRANCH if(_CBEnvColor.w>.0001){
  float3 l;
  float weight=CBLocalRay(wp,l);
  float f=saturate(.39+.61*dot(n,l));
  float h=saturate(dot(n,normalize(view+l+float3(0,.0001,0))));
  // Keep the chroma in bright skin and cloth. Cool reflected light on the unlit side.
  float3 lamp=_CBEnvColor.rgb;
  float response=weight/(1+weight);
  float direct=f*(.095+.40*dot(c,float3(.24,.67,.09)));
  float rim=edge*(.035+.155*saturate(dot(n,l)));
  float spec=pow(h,27)*lerp(.165,.048,protect);
  float3 radiance=lamp*response*(direct+spec+rim);
  float3 reserve=1-saturate(paint);
  paint+=radiance*reserve/max(reserve+.55*radiance,.001);
  float side=smoothstep(-.42,.71,dot(n,l));
  paint*=1-response*(1-side)*float3(.108,.072,.036);
 }
 UNITY_BRANCH if(_CBEnvLeft.w+_CBEnvRight.w>0)
  paint*=1-.32*_CBEnvFloor.w*max(CBFootShade(wp,_CBEnvLeft),CBFootShade(wp,_CBEnvRight));
 result=lerp(c,saturate(paint),_CBEnvSky.w*(1-.48*preserveFill));
 }
 return result;
}
float3 CBEnvironment(float3 c,float3 wp,float3 normal,float3 view,float protect){
 return CBReceiveEnvironment(c,wp,normal,view,protect,protect);
}
#endif
